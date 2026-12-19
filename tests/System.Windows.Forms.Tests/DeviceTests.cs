// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Devices;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The native device features (<see cref="Device"/>) with the scriptable fakes of <see cref="HeadlessDevice"/>: async
///  and cancellation semantics, the native file dialogs and date picker, keyboard inference, safe areas, notifications
///  and deep links; and the desktop behavior without a platform device.
/// </summary>
public class DeviceTests : HeadlessTest, IDisposable
{
    private readonly HeadlessDevice _device = new();

    public DeviceTests()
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

    private string TempFile(string name, string content)
    {
        string path = Path.Combine(_device.FileSystem.CacheDirectory, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Desktop: no platform device
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void WithoutPlatformDevice_ModulesAreUnsupportedOrFallBack()
    {
        Platform.Device = null;
        try
        {
            Assert.False(Device.Valid);
            Assert.False(Device.Media.IsSupported);
            Assert.False(Device.Sharing.IsSupported);
            Assert.False(Device.SecureStorage.IsSupported);
            Assert.False(Device.Geolocation.IsSupported);
            Assert.False(Device.LocalNotification.IsSupported);
            Assert.Throws<PlatformNotSupportedException>(() => { _ = Device.Media.PickPhotoAsync(); });
            Assert.Throws<PlatformNotSupportedException>(() => { _ = Device.Sharing.ShareTextAsync("t", "x"); });
            Assert.Throws<PlatformNotSupportedException>(() => Device.SecureStorage.Get("k"));
            Assert.Throws<PlatformNotSupportedException>(() => Device.LocalNotification.Show("a", "b"));
            Assert.Equal(PermissionStatus.Unknown, Device.Permissions.Check(PermissionType.Camera));
            Assert.Equal(PermissionStatus.Unknown, Run(Device.Permissions.RequestAsync(PermissionType.Camera)));
            Assert.True(Device.Launcher.IsSupported);
            Assert.True(Run(Device.Launcher.CanOpenAsync("https://example.com")));
            Assert.False(Run(Device.Launcher.CanOpenAsync("not a url")));
            Assert.True(Directory.Exists(Device.FileSystem.AppDataDirectory));
            Assert.True(Directory.Exists(Device.FileSystem.CacheDirectory));

            // The status bar keeps its values.
            Device.StatusBar.BackColor = Color.Red;
            Assert.Equal(Color.Red, Device.StatusBar.BackColor);
            Assert.Null(Device.AppLinks.LaunchUri);
        }
        finally
        {
            Platform.Device = _device;
        }
    }

    [Fact]
    public void DesktopPreferences_AreAJsonFilePerStore()
    {
        string directory = Path.Combine(Path.GetTempPath(), "winformsnt-prefs-" + Guid.NewGuid().ToString("N"));
        try
        {
            NTJsonPreferences store = new(directory);
            store.Set("name", "Ada", null);
            store.Set("count", "3", "other");
            Assert.True(File.Exists(Path.Combine(directory, "preferences.json")));
            Assert.True(File.Exists(Path.Combine(directory, "preferences.other.json")));

            NTJsonPreferences reloaded = new(directory);
            Assert.Equal("Ada", reloaded.Get("name", null));
            Assert.Equal("3", reloaded.Get("count", "other"));
            Assert.False(reloaded.ContainsKey("count", null));
            reloaded.Clear("other");
            Assert.Null(new NTJsonPreferences(directory).Get("count", "other"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Async and cancellation semantics
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void PickPhotoAsync_CompletesOnTheUIThread_AfterTheCaller()
    {
        string path = TempFile("photo.png", "png");
        _device.Media.PickHandler = (kind, max) => Task.Run(() => (IReadOnlyList<FileResult>?)[new FileResult(path, "image/png")]);
        Thread? completedOn = null;

        Task<FileResult?> task = Device.Media.PickPhotoAsync();
        task.ContinueWith(_ => completedOn = Thread.CurrentThread, TaskContinuationOptions.ExecuteSynchronously);
        Assert.False(task.IsCompleted);

        FileResult? result = Run(task);
        Assert.Equal(path, result!.FullPath);
        Assert.Equal("photo.png", result.FileName);
        Assert.Equal("image/png", result.ContentType);
        Assert.Equal(3, result.Length);
        Assert.Same(NTDispatcher.UIThread, completedOn);
        Assert.Equal([(PlatformMediaKind.Photo, 1)], _device.Media.PickRequests);
    }

    [Fact]
    public void Cancellation_CompletesWithNullOrFalse_NotAnException()
    {
        _device.Media.PickHandler = (_, _) => Task.FromCanceled<IReadOnlyList<FileResult>?>(new CancellationToken(true));
        Assert.Null(Run(Device.Media.PickPhotoAsync()));

        _device.Media.CaptureHandler = _ => Task.FromException<FileResult?>(new OperationCanceledException());
        Assert.Null(Run(Device.Media.CapturePhotoAsync()));

        // The default fake: the user closes the picker.
        _device.Media.PickHandler = (_, _) => Task.FromResult<IReadOnlyList<FileResult>?>(null);
        Assert.Empty(Run(Device.Media.PickMultipleAsync(photos: true, videos: true, maximumCount: 5)));
        Assert.Equal((PlatformMediaKind.Photo | PlatformMediaKind.Video, 5), _device.Media.PickRequests[^1]);

        _device.Sharing.Handler = _ => Task.FromCanceled<bool>(new CancellationToken(true));
        Assert.False(Run(Device.Sharing.ShareTextAsync("Title", "Hello")));
    }

    [Fact]
    public void PlatformErrors_AreRethrown()
    {
        _device.Media.CaptureHandler = _ => Task.FromException<FileResult?>(new IOException("no camera"));
        Task<FileResult?> task = Device.Media.CaptureVideoAsync();
        long end = Environment.TickCount64 + 2000;
        while (!task.IsCompleted && Environment.TickCount64 < end)
        {
            DoEvents();
        }

        Assert.IsType<IOException>(task.Exception!.InnerException);
    }

    [Fact]
    public void Request_WaitsInAModalLoop_WhileTheUIThreadKeepsRunning()
    {
        bool timerRan = false;
        _device.Permissions.RequestHandler = async permission =>
        {
            await Task.Delay(100).ConfigureAwait(false);
            return PermissionStatus.Granted;
        };
        NTDispatcher.Post(() => timerRan = true);

        Assert.Equal(PermissionStatus.Granted, Device.Permissions.Request(PermissionType.Camera));
        Assert.True(timerRan);
        Assert.Equal(PermissionStatus.Granted, Device.Permissions.Check(PermissionType.Camera));
        Assert.Equal([PermissionType.Camera], _device.Permissions.Requests);
        Assert.True(Device.Permissions.OpenAppSettings());
    }

    [Fact]
    public void Sharing_SendsTextUrisAndFiles()
    {
        Assert.True(Run(Device.Sharing.ShareTextAsync("Title", "Hello")));
        Assert.True(Run(Device.Sharing.ShareUriAsync("Link", "https://example.com/a")));
        string path = TempFile("doc.txt", "text");
        Assert.True(Run(Device.Sharing.ShareFileAsync("File", path)));
        Assert.True(Run(Device.Sharing.ShareFilesAsync("Streams", new Dictionary<string, Stream> { ["a.txt"] = new MemoryStream([1, 2, 3]) })));

        Assert.Equal("Hello", _device.Sharing.Requests[0].Text);
        Assert.Equal(new Uri("https://example.com/a"), _device.Sharing.Requests[1].Uri);
        Assert.Equal(path, _device.Sharing.Requests[2].Files[0].Path);
        string streamed = _device.Sharing.Requests[3].Files[0].Path;
        Assert.Equal("a.txt", Path.GetFileName(streamed));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(streamed));
        Assert.StartsWith(_device.FileSystem.CacheDirectory, streamed);
    }

    [Fact]
    public void Launcher_UsesThePlatform()
    {
        Assert.True(Run(Device.Launcher.CanOpenAsync("geo:0,0?q=Rome")));
        Assert.False(Run(Device.Launcher.CanOpenAsync("lyft://ride")));
        Assert.True(Device.Launcher.Open("https://example.com"));
        Assert.False(Device.Launcher.Open("lyft://ride"));
        Assert.Equal([new Uri("https://example.com")], _device.Launcher.Opened);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Storage
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void SecureStorage_And_Preferences_RoundTrip()
    {
        Device.SecureStorage.Set("token", "s3cret");
        Assert.Equal("s3cret", Device.SecureStorage.Get("token"));
        Assert.True(Device.SecureStorage.Remove("token"));
        Assert.Null(Device.SecureStorage.Get("token"));

        Device.Preferences.Set("count", 42);
        Device.Preferences.Set("ratio", 0.25);
        Device.Preferences.Set("on", true);
        DateTime when = new(2026, 11, 15, 10, 30, 0, DateTimeKind.Utc);
        Device.Preferences.Set("when", when);
        Device.Preferences.Set("name", "Ada", "profile");
        Assert.Equal(42, Device.Preferences.Get("count", 0));
        Assert.Equal(0.25, Device.Preferences.Get("ratio", 0.0));
        Assert.True(Device.Preferences.Get("on", false));
        Assert.Equal(when, Device.Preferences.Get("when", DateTime.MinValue));
        Assert.Equal("Ada", Device.Preferences.Get("name", "", "profile"));
        Assert.Equal("none", Device.Preferences.Get("name", "none"));
        Assert.Equal(7, Device.Preferences.Get("name", 7, "profile"));
        Device.Preferences.Remove("count");
        Assert.False(Device.Preferences.ContainsKey("count"));
    }

    [Fact]
    public void FileSystem_And_ApplicationPaths_UseTheAppSandbox()
    {
        Assert.Equal(_device.FileSystem.AppDataDirectory, Device.FileSystem.AppDataDirectory);
        Assert.StartsWith(_device.FileSystem.AppDataDirectory, Application.UserAppDataPath);
        Assert.StartsWith(_device.FileSystem.AppDataDirectory, Application.LocalUserAppDataPath);
        Assert.StartsWith(_device.FileSystem.AppDataDirectory, Application.CommonAppDataPath);

        _device.FileSystem.PackageFiles["data/seed.txt"] = "seed"u8.ToArray();
        Assert.True(Device.FileSystem.AppPackageFileExists("data/seed.txt"));
        using StreamReader reader = new(Run(Device.FileSystem.OpenAppPackageFileAsync("data/seed.txt")));
        Assert.Equal("seed", reader.ReadToEnd());

        Device.FileSystem.WriteText("notes.txt", "hello");
        Assert.Equal("hello", File.ReadAllText(Path.Combine(_device.FileSystem.AppDataDirectory, "notes.txt")));
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Native file dialogs
    // -----------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Images|*.png;*.jpg;*.jpeg|All files|*.*", 1, "image/png,image/jpeg")]
    [InlineData("Images|*.png;*.jpg;*.jpeg|All files|*.*", 2, "*/*")]
    [InlineData("Text|*.txt|CSV|*.csv", 2, "text/csv")]
    [InlineData("Data|*.xyz", 1, "*/*")]
    [InlineData("PDF|*.PDF", 9, "application/pdf")]
    [InlineData("", 1, "*/*")]
    public void Filter_MapsToMimeTypes(string filter, int index, string expected)
        => Assert.Equal(expected.Split(','), NTMimeTypes.FromFilter(filter, index));

    [Fact]
    public void OpenFileDialog_UsesTheNativePicker()
    {
        string a = TempFile("a.txt", "A");
        string b = TempFile("b.txt", "BB");
        _device.FilePicker.OpenHandler = request => Task.Run(() => (IReadOnlyList<FileResult>?)[new FileResult(a) { ContentUri = "content://docs/a" }, new FileResult(b) { ContentUri = "content://docs/b" }]);
        using OpenFileDialog dialog = new() { Filter = "Text|*.txt|All|*.*", Multiselect = true };
        int fileOk = 0;
        dialog.FileOk += (s, e) => fileOk++;

        Assert.Equal(DialogResult.OK, dialog.ShowDialog());
        Assert.Equal([a, b], dialog.FileNames);
        Assert.Equal(["content://docs/a", "content://docs/b"], dialog.ContentUris);
        Assert.Equal(1, fileOk);
        Assert.Equal(["text/plain"], _device.FilePicker.OpenRequests[0].ContentTypes);
        Assert.True(_device.FilePicker.OpenRequests[0].Multiple);
        using (StreamReader reader = new(dialog.OpenFile()))
        {
            Assert.Equal("A", reader.ReadToEnd());
        }

        // Cancelled.
        _device.FilePicker.OpenHandler = _ => Task.FromResult<IReadOnlyList<FileResult>?>(null);
        Assert.Equal(DialogResult.Cancel, dialog.ShowDialog());

        // FileOk can cancel.
        _device.FilePicker.OpenHandler = _ => Task.FromResult<IReadOnlyList<FileResult>?>([new FileResult(b)]);
        dialog.FileOk += (s, e) => e.Cancel = true;
        Assert.Equal(DialogResult.Cancel, dialog.ShowDialog());
    }

    [Fact]
    public void OpenFileDialog_NTUseNativeDialogFalse_ShowsTheManagedDialog()
    {
        using OpenFileDialog dialog = new() { UseNativeDialog = false };
        bool shown = false;
        void Handler(object? sender, Form form)
        {
            shown = true;
            form.Shown += (s, e) => form.BeginInvoke(() => form.DialogResult = DialogResult.Cancel);
        }

        CommonDialog.NTShowing += Handler;
        try
        {
            Assert.Equal(DialogResult.Cancel, dialog.ShowDialog());
        }
        finally
        {
            CommonDialog.NTShowing -= Handler;
        }

        Assert.True(shown);
        Assert.Empty(_device.FilePicker.OpenRequests);
    }

    private sealed class DocumentResult(string path, MemoryStream document) : FileResult(path)
    {
        public override Stream OpenWrite() => document;
    }

    [Fact]
    public void SaveFileDialog_ProposesTheName_AndWritesTheDocument()
    {
        string local = TempFile("report.csv", "");
        MemoryStream document = new();
        _device.FilePicker.SaveHandler = request => Task.FromResult<FileResult?>(new DocumentResult(local, document) { ContentUri = "content://docs/report" });
        using SaveFileDialog dialog = new() { FileName = "report", DefaultExt = "csv", Filter = "CSV|*.csv", Title = "Export" };

        Assert.Equal(DialogResult.OK, dialog.ShowDialog());
        PlatformFileSaveRequest request = _device.FilePicker.SaveRequests[0];
        Assert.Equal("report.csv", request.SuggestedName);
        Assert.Equal("text/csv", request.ContentType);
        Assert.Equal("Export", request.Title);
        Assert.Equal(local, dialog.FileName);
        Assert.Same(document, dialog.OpenFile());
    }

    [Fact]
    public void FolderBrowserDialog_UsesTheNativePicker()
    {
        _device.FilePicker.FolderHandler = title => Task.FromResult<FileResult?>(new FileResult("/storage/emulated/0/Download", "vnd.android.document/directory") { ContentUri = "content://tree/primary%3ADownload" });
        using FolderBrowserDialog dialog = new() { Description = "Pick" };

        Assert.Equal(DialogResult.OK, dialog.ShowDialog());
        Assert.Equal("/storage/emulated/0/Download", dialog.SelectedPath);
        Assert.Equal("content://tree/primary%3ADownload", dialog.SelectedUri);
        Assert.Equal(["Pick"], _device.FilePicker.FolderRequests);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Native DateTimePicker
    // -----------------------------------------------------------------------------------------------------------------

    private static (Form Form, DateTimePicker Picker) ShowPicker(Action<DateTimePicker> setup)
    {
        DateTimePicker picker = new() { Bounds = new Rectangle(10, 10, 200, 23) };
        setup(picker);
        Form form = new() { ClientSize = new Size(300, 100) };
        form.Controls.Add(picker);
        form.Show();
        DoEvents();
        return (form, picker);
    }

    [Fact]
    public void DateTimePicker_DropDown_OpensTheNativeDatePicker()
    {
        DateTime start = new(2026, 3, 10, 14, 25, 0);
        _device.DateTimePicker.DateHandler = (value, min, max) => Task.Run(() => (DateTime?)new DateTime(2026, 3, 20));
        (Form form, DateTimePicker picker) = ShowPicker(p =>
        {
            p.MinDate = new DateTime(2026, 1, 1);
            p.MaxDate = new DateTime(2026, 12, 31);
            p.Value = start;
        });
        using (form)
        {
            List<string> events = [];
            picker.DropDown += (s, e) => events.Add("DropDown");
            picker.ValueChanged += (s, e) => events.Add("ValueChanged");
            picker.CloseUp += (s, e) => events.Add("CloseUp");

            picker.NTDropDown();
            long end = Environment.TickCount64 + 3000;
            while (!events.Contains("CloseUp") && Environment.TickCount64 < end)
            {
                NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
            }

            Assert.Equal(["DropDown", "ValueChanged", "CloseUp"], events);
            Assert.Equal(new DateTime(2026, 3, 20, 14, 25, 0), picker.Value);
            (DateTime value, DateTime min, DateTime max) = Assert.Single(_device.DateTimePicker.DateRequests);
            Assert.Equal(start.Date, value);
            Assert.Equal(new DateTime(2026, 1, 1), min);
            Assert.Equal(new DateTime(2026, 12, 31), max);
            Assert.Empty(_device.DateTimePicker.TimeRequests);
        }
    }

    [Fact]
    public void DateTimePicker_TimeFormat_OpensTheTimePicker_AndCancelKeepsTheValue()
    {
        DateTime start = new(2026, 3, 10, 9, 5, 0);
        _device.DateTimePicker.TimeHandler = (value, is24) => Task.FromResult<TimeSpan?>(new TimeSpan(17, 45, 0));
        (Form form, DateTimePicker picker) = ShowPicker(p =>
        {
            p.Format = DateTimePickerFormat.Custom;
            p.CustomFormat = "HH:mm";
            p.Value = start;
        });
        using (form)
        {
            int closeUps = 0;
            picker.CloseUp += (s, e) => closeUps++;
            picker.NTDropDown();
            for (int i = 0; i < 5 && closeUps == 0; i++)
            {
                DoEvents();
            }

            Assert.Equal(new DateTime(2026, 3, 10, 17, 45, 0), picker.Value);
            Assert.Empty(_device.DateTimePicker.DateRequests);
            Assert.True(Assert.Single(_device.DateTimePicker.TimeRequests).Is24Hour);

            // Cancelled: unchanged, CloseUp raised.
            _device.DateTimePicker.TimeHandler = (value, is24) => Task.FromResult<TimeSpan?>(null);
            picker.NTDropDown();
            for (int i = 0; i < 5 && closeUps == 1; i++)
            {
                DoEvents();
            }

            Assert.Equal(2, closeUps);
            Assert.Equal(new DateTime(2026, 3, 10, 17, 45, 0), picker.Value);
        }
    }

    [Fact]
    public void DateTimePicker_TapOnTheField_OpensTheNativePicker()
    {
        (Form form, DateTimePicker picker) = ShowPicker(p => p.Value = new DateTime(2026, 5, 1));
        using (form)
        {
            Point inside = picker.NTClientOriginOnSurface;
            WindowOf(form).Click(inside.X + 20, inside.Y + 10);
            DoEvents();
            Assert.Single(_device.DateTimePicker.DateRequests);
        }
    }

    [Fact]
    public void OpenFileDialog_NativeUIDialogsNt_ShowsTheManagedDialog()
    {
        using OpenFileDialog dialog = new();
        bool shown = false;
        void Handler(object? sender, Form form)
        {
            shown = true;
            form.Shown += (s, e) => form.BeginInvoke(() => form.DialogResult = DialogResult.Cancel);
        }

        CommonDialog.NTShowing += Handler;
        NativeUI.Dialogs = NativeUIMode.Nt;
        try
        {
            Assert.Equal(DialogResult.Cancel, dialog.ShowDialog());
        }
        finally
        {
            NativeUI.Dialogs = NativeUIMode.Native;
            CommonDialog.NTShowing -= Handler;
        }

        Assert.True(shown);
        Assert.Empty(_device.FilePicker.OpenRequests);
    }

    [Fact]
    public void DateTimePicker_NativeUIDateTimePickerNt_ShowsTheCalendar()
    {
        (Form form, DateTimePicker picker) = ShowPicker(p => { });
        NativeUI.DateTimePicker = NativeUIMode.Nt;
        try
        {
            using (form)
            {
                picker.NTDropDown();
                DoEvents();
                Assert.Empty(_device.DateTimePicker.DateRequests);
                Assert.True(picker.NTDroppedDown);
                picker.NTCloseUp();
            }
        }
        finally
        {
            NativeUI.DateTimePicker = NativeUIMode.Native;
        }
    }

    [Fact]
    public void DateTimePicker_NTNativePickerFalse_ShowsTheCalendar()
    {
        (Form form, DateTimePicker picker) = ShowPicker(p => p.NativePicker = false);
        using (form)
        {
            picker.NTDropDown();
            DoEvents();
            Assert.Empty(_device.DateTimePicker.DateRequests);
            Assert.True(picker.NTDroppedDown);
            picker.NTCloseUp();
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Keyboard
    // -----------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("(999) 000-0000", SoftKeyboardType.Phone)]
    [InlineData("+00 000 000 0000", SoftKeyboardType.Phone)]
    [InlineData("00000", SoftKeyboardType.Number)]
    [InlineData("00/00/0000", SoftKeyboardType.Number)]
    [InlineData(">L<??????", null)]
    [InlineData("AAA-000", null)]
    [InlineData("", null)]
    public void MaskKeyboard_IsInferredFromTheMask(string mask, SoftKeyboardType? expected)
        => Assert.Equal(expected, NTSoftKeyboard.MaskKeyboard(mask));

    [Fact]
    public void KeyboardType_IsInferredFromTheControl()
    {
        Assert.Equal(SoftKeyboardType.Password, NTSoftKeyboard.For(new TextBox { PasswordChar = '*' }).KeyboardType);
        Assert.Equal(SoftKeyboardType.Password, NTSoftKeyboard.For(new TextBox { UseSystemPasswordChar = true }).KeyboardType);
        Assert.Equal(SoftKeyboardType.Phone, NTSoftKeyboard.For(new MaskedTextBox("(999) 000-0000")).KeyboardType);
        Assert.Equal(SoftKeyboardType.Text, NTSoftKeyboard.For(new TextBox()).KeyboardType);
        Assert.Equal(SoftKeyboardType.Email, NTSoftKeyboard.For(new TextBox { AutofillHint = AutofillHint.Email }).KeyboardType);
        Assert.Equal(SoftKeyboardType.Number, NTSoftKeyboard.For(new TextBox { AutofillHint = AutofillHint.OneTimeCode }).KeyboardType);
        Assert.Equal(SoftKeyboardType.Url, NTSoftKeyboard.For(new TextBox { KeyboardType = SoftKeyboardType.Url, PasswordChar = '*' }).KeyboardType);

        PlatformTextInputOptions multiline = NTSoftKeyboard.For(new TextBox { Multiline = true, AutoCorrect = true, AutoCapitalize = SoftKeyboardCapitalization.Sentences });
        Assert.True(multiline.Multiline);
        Assert.True(multiline.AutoCorrect);
        Assert.Equal(SoftKeyboardCapitalization.Sentences, multiline.Capitalization);

        PlatformTextInputOptions next = NTSoftKeyboard.For(new TextBox { ReturnKey = SoftKeyboardReturnKey.Next, AutofillHint = AutofillHint.Username });
        Assert.Equal(SoftKeyboardReturnKey.Next, next.ReturnKey);
        Assert.Equal(AutofillHint.Username, next.AutofillHint);
    }

    [Fact]
    public void KeyboardOptions_AreSentToTheWindow_ForTheFocusedEditor()
    {
        TextBox password = new() { Bounds = new Rectangle(10, 10, 100, 23), PasswordChar = '*' };
        NumericUpDown amount = new() { Bounds = new Rectangle(10, 40, 100, 23), DecimalPlaces = 2, Minimum = -10 };
        NumericUpDown count = new() { Bounds = new Rectangle(10, 70, 100, 23) };
        TextBox email = new() { Bounds = new Rectangle(10, 100, 100, 23), KeyboardType = SoftKeyboardType.Email, ReturnKey = SoftKeyboardReturnKey.Send };
        using Form form = new() { ClientSize = new Size(200, 200) };
        form.Controls.AddRange([password, amount, count, email]);
        form.Show();
        DoEvents();
        HeadlessWindow window = WindowOf(form);

        password.Focus();
        DoEvents();
        Assert.Equal(SoftKeyboardType.Password, window.TextInputOptions!.KeyboardType);

        amount.Focus();
        DoEvents();
        Assert.Equal(SoftKeyboardType.Decimal, window.TextInputOptions!.KeyboardType);
        Assert.True(window.TextInputOptions.Signed);

        count.Focus();
        DoEvents();
        Assert.Equal(SoftKeyboardType.Number, window.TextInputOptions!.KeyboardType);
        Assert.False(window.TextInputOptions.Signed);

        email.Focus();
        DoEvents();
        Assert.Equal(SoftKeyboardType.Email, window.TextInputOptions!.KeyboardType);
        Assert.Equal(SoftKeyboardReturnKey.Send, window.TextInputOptions.ReturnKey);

        // A change while focused is sent again.
        email.KeyboardType = SoftKeyboardType.Url;
        DoEvents();
        Assert.Equal(SoftKeyboardType.Url, window.TextInputOptions!.KeyboardType);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Safe area and status bar
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void SafeArea_ExcludesTheSystemBarsAndTheKeyboard()
    {
        Size phone = new(411, 731);
        Assert.Equal(new Rectangle(0, 24, 411, 659), NTSafeArea.WorkingArea(phone, new Padding(0, 24, 0, 48), 0));

        // The keyboard covers the navigation bar.
        Assert.Equal(new Rectangle(0, 24, 411, 427), NTSafeArea.WorkingArea(phone, new Padding(0, 24, 0, 48), 280));

        // Landscape with the navigation bar and a cutout on the sides.
        Assert.Equal(new Rectangle(30, 24, 635, 387), NTSafeArea.WorkingArea(new Size(731, 411), new Padding(30, 24, 66, 0), 0));

        // Never empty.
        Assert.Equal(new Rectangle(0, 100, 100, 1), NTSafeArea.WorkingArea(new Size(100, 100), new Padding(0, 200, 0, 0), 0));
    }

    [Fact]
    public void StatusBar_GoesToThePlatform()
    {
        Device.StatusBar.BackColor = Color.Teal;
        Device.StatusBar.TextColor = StatusBarTextColor.White;
        Device.StatusBar.Visible = false;
        Assert.Equal(Color.Teal, _device.StatusBar.BackColor);
        Assert.Equal(StatusBarTextColor.White, _device.StatusBar.TextColor);
        Assert.False(_device.StatusBar.Visible);
        Assert.True(Device.StatusBar.IsSupported);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Notifications, deep links, location
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Notification_TapRaisesResponded_WithItsData()
    {
        List<string> events = [];
        Device.LocalNotification.Presented += (s, e) => events.Add($"presented {e.Title}");
        Device.LocalNotification.Responded += (s, e) => events.Add($"responded {e.Id == 0} {e.Title} {e.Data}");

        int id = Device.LocalNotification.Show("Hello", "Body", data: "order:42");
        DoEvents();
        _device.TapNotification(id);
        DoEvents();
        Assert.Equal(["presented Hello", "responded False Hello order:42"], events);

        int scheduled = Device.LocalNotification.Schedule("Later", "In 10 s", DateTime.Now.AddSeconds(10));
        Assert.NotEqual(id, scheduled);
        Assert.Equal(scheduled, Assert.Single(_device.LocalNotifications.Scheduled).Notification.Id);
        Device.LocalNotification.Cancel(scheduled);
        Assert.Empty(_device.LocalNotifications.Scheduled);
    }

    [Fact]
    public void Notification_TapBeforeAHandler_IsDeliveredToTheFirstHandler()
    {
        PlatformDeviceEvents.RaiseNotificationResponded(7, "Launch", "Body", null);
        DoEvents();
        LocalNotificationEventArgs? received = null;
        Device.LocalNotification.Responded += (s, e) => received = e;
        DoEvents();
        Assert.Equal(7, received!.Id);
    }

    [Fact]
    public void NotifyIcon_BalloonTip_IsANotification_AndATapClicksIt()
    {
        using NotifyIcon icon = new() { Visible = true, Text = "App" };
        int clicked = 0;
        int shown = 0;
        icon.BalloonTipClicked += (s, e) => clicked++;
        icon.BalloonTipShown += (s, e) => shown++;

        icon.ShowBalloonTip(1000, "Saved", "The file was saved.", ToolTipIcon.Info);
        PlatformNotification notification = Assert.Single(_device.LocalNotifications.Shown);
        Assert.Equal("Saved", notification.Title);
        Assert.Null(icon.NTBalloonTip);
        Assert.Equal(1, shown);

        _device.TapNotification(notification.Id);
        DoEvents();
        Assert.Equal(1, clicked);
    }

    [Fact]
    public void DeepLink_RaisesLinkReceived_OnTheUIThread()
    {
        _device.AppLinks.LaunchUri = new Uri("winformsnt://gallery/start");
        Assert.Equal(new Uri("winformsnt://gallery/start"), Device.AppLinks.LaunchUri);

        Uri? received = null;
        Thread? thread = null;
        Device.AppLinks.LinkReceived += (s, e) =>
        {
            received = e.Uri;
            thread = Thread.CurrentThread;
        };

        Task.Run(() => _device.OpenLink(new Uri("winformsnt://gallery/device?tab=2"))).Wait();
        Assert.Null(received);
        DoEvents();
        Assert.Equal(new Uri("winformsnt://gallery/device?tab=2"), received);
        Assert.Same(NTDispatcher.UIThread, thread);
        Assert.Equal(received, Device.AppLinks.LastUri);
    }

    [Fact]
    public void Geolocation_RequestsThePermission_AndListens()
    {
        _device.Geolocation.Location = new Location(41.9, 12.5) { Accuracy = 10 };
        Location? location = Run(Device.Geolocation.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.High, TimeSpan.FromSeconds(5))));
        Assert.Equal(41.9, location!.Latitude);
        Assert.Equal([PermissionType.LocationWhenInUse], _device.Permissions.Requests);

        List<double> latitudes = [];
        Device.Geolocation.LocationChanged += (s, e) => latitudes.Add(e.Location.Latitude);
        Assert.True(Run(Device.Geolocation.StartListeningForegroundAsync()));
        _device.Geolocation.Move(new Location(45.0, 7.6));
        DoEvents();
        Assert.Equal([45.0], latitudes);
        Device.Geolocation.StopListening();
        Assert.False(_device.Geolocation.Listening);
    }

    [Fact]
    public void Geolocation_Denied_ReturnsNull()
    {
        _device.Permissions.RequestHandler = _ => Task.FromResult(PermissionStatus.Denied);
        _device.Geolocation.Location = new Location(1, 2);
        Assert.Null(Run(Device.Geolocation.GetLocationAsync()));
        Assert.Null(Device.Geolocation.GetLastKnownLocation());
        Assert.False(Run(Device.Geolocation.StartListeningForegroundAsync()));
    }

    [Fact]
    public void Geolocation_Timeout_ReturnsNull()
    {
        _device.Permissions.Statuses[PermissionType.LocationWhenInUse] = PermissionStatus.Granted;
        Assert.Null(Run(Device.Geolocation.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.Best, TimeSpan.FromMilliseconds(50)))));
        Assert.InRange(Location.CalculateDistance(new Location(48.8566, 2.3522), new Location(41.9028, 12.4964)), 1090, 1120);
    }
}
