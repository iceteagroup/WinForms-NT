// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Windows.Forms.Devices;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The second batch of device features with the fakes of <see cref="HeadlessDevice"/>: contacts, biometrics, the
///  barcode scanner and its pluggable decoder, e-mail, SMS, dialer, maps, vibration and haptics; the links built for
///  the map applications and <c>mailto:</c>; and the desktop behavior without a platform device.
/// </summary>
public class DeviceCommunicationTests : HeadlessTest, IDisposable
{
    private readonly HeadlessDevice _device = new();

    public DeviceCommunicationTests()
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

    /// <summary>A decoder that "reads" a code when the top-left pixel is dark, and reports the frames it saw.</summary>
    private sealed class DarkCornerDecoder : IBarcodeDecoder
    {
        public List<(int Width, int Height, byte First)> Frames { get; } = [];

        public BarcodeResult? Decode(BarcodeLuminanceImage image, BarcodeFormat formats)
        {
            lock (Frames)
            {
                Frames.Add((image.Width, image.Height, image.Luminance[0]));
            }

            return image.Luminance[0] < 64 && (formats & BarcodeFormat.QrCode) != 0
                ? new BarcodeResult($"dark {image.Width}x{image.Height}", BarcodeFormat.QrCode)
                : null;
        }
    }

    private static BarcodeLuminanceImage Frame(byte first, int width = 4, int height = 3)
    {
        byte[] luminance = new byte[width * height];
        Array.Fill(luminance, (byte)255);
        luminance[0] = first;
        return new BarcodeLuminanceImage(luminance, width, height);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Desktop: no platform device
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void WithoutPlatformDevice_Batch2ModulesAreUnsupportedOrFallBack()
    {
        Platform.Device = null;
        try
        {
            Assert.False(Device.Contacts.IsSupported);
            Assert.Throws<PlatformNotSupportedException>(() => { _ = Device.Contacts.PickContactAsync(); });

            // Biometrics report "not available" (the application falls back to its own sign-in).
            Assert.False(Device.Authentication.IsSupported);
            Assert.False(Device.Authentication.IsAvailable);
            Assert.Equal(BiometricKind.None, Device.Authentication.Kind);
            Assert.Equal(BiometricAvailability.NotAvailable, Device.Authentication.Availability);
            Assert.Equal(BiometricResult.NotAvailable, Run(Device.Authentication.AuthenticateAsync("Sign in")));
            Assert.False(Device.Authentication.Authenticate("Title", "Sign in"));

            Assert.False(Device.BarcodeScanner.IsSupported);
            Assert.True(Device.BarcodeScanner.NeedsDecoder);
            Assert.Throws<PlatformNotSupportedException>(() => { _ = Device.BarcodeScanner.ScanAsync(); });

            Assert.False(Device.Sms.IsSupported);
            Assert.False(Device.Sms.IsComposeSupported);
            Assert.Throws<PlatformNotSupportedException>(() => { _ = Device.Sms.ComposeAsync("hi", "123"); });

            Assert.False(Device.Vibration.IsSupported);
            Assert.Throws<PlatformNotSupportedException>(() => Device.Vibration.Vibrate(100));
            Assert.False(Device.HapticFeedback.IsSupported);
            Assert.Throws<PlatformNotSupportedException>(() => Device.HapticFeedback.Perform(HapticFeedbackType.Click));

            // No on-device language model.
            Assert.False(Device.AI.IsSupported);
            Assert.Null(Device.AI.ModelName);
            Assert.Equal(AIModelAvailability.NotSupported, Run(Device.AI.GetStatusAsync()).Availability);
            Assert.Throws<PlatformNotSupportedException>(() => Device.AI.ChatClient);
            Assert.Throws<PlatformNotSupportedException>(() => { _ = Device.AI.DownloadModelAsync(); });
            Assert.Throws<PlatformNotSupportedException>(() => { _ = Device.AI.AskAsync("Hello"); });

            // E-mail, dialer and maps open links with the shell; mailto: cannot attach files.
            Assert.True(Device.Email.IsSupported);
            Assert.True(Device.Email.IsComposeSupported);
            Assert.True(Device.PhoneDialer.IsSupported);
            Assert.True(Device.Map.IsSupported);
            string file = Path.Combine(Path.GetTempPath(), $"winformsnt-attachment-{Guid.NewGuid():N}.txt");
            File.WriteAllText(file, "x");
            try
            {
                EmailMessage message = new("Subject", "Body", "a@example.com") { Attachments = { new EmailAttachment(file) } };
                Assert.Throws<PlatformNotSupportedException>(() => { _ = Device.Email.ComposeAsync(message); });
            }
            finally
            {
                File.Delete(file);
            }
        }
        finally
        {
            Platform.Device = _device;
        }
    }

    [Fact]
    public void WithoutPlatformDevice_DecodeImage_UsesTheApplicationDecoder()
    {
        Platform.Device = null;
        string path = Path.Combine(Path.GetTempPath(), $"winformsnt-code-{Guid.NewGuid():N}.png");
        try
        {
            using (Bitmap bitmap = new(6, 5))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.White);
                }

                bitmap.SetPixel(0, 0, Color.Black);
                bitmap.Save(path, ImageFormat.Png);
            }

            Assert.Throws<PlatformNotSupportedException>(() => { _ = Device.BarcodeScanner.DecodeImageAsync(path); });

            DarkCornerDecoder decoder = new();
            Device.BarcodeScanner.Decoder = decoder;
            IReadOnlyList<BarcodeResult> results = Run(Device.BarcodeScanner.DecodeImageAsync(path));
            BarcodeResult result = Assert.Single(results);
            Assert.Equal("dark 6x5", result.Text);
            Assert.Equal(BarcodeFormat.QrCode, result.Format);
            Assert.Empty(Run(Device.BarcodeScanner.DecodeImageAsync(path, BarcodeFormat.Linear)));

            // Still no scanner without a camera.
            Assert.False(Device.BarcodeScanner.IsSupported);
        }
        finally
        {
            File.Delete(path);
            Platform.Device = _device;
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Contacts
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void PickContact_ReturnsTheContact_OrNullWhenCancelled()
    {
        Assert.True(Device.Contacts.IsSupported);
        Assert.Null(Run(Device.Contacts.PickContactAsync()));

        _device.Contacts.Handler = () => Task.Run(() => (Contact?)new Contact("42", null, "Ada", null, "Lovelace", null,
            [new ContactPhone("+39 02 1234", "mobile")], [new ContactEmail("ada@example.com")]));
        Thread? completedOn = null;
        Task<Contact?> task = Device.Contacts.PickContactAsync();
        task.ContinueWith(_ => completedOn = Thread.CurrentThread, TaskContinuationOptions.ExecuteSynchronously);
        Contact contact = Run(task)!;
        Assert.Same(NTDispatcher.UIThread, completedOn);
        Assert.Equal("Ada Lovelace", contact.DisplayName);
        Assert.Equal("+39 02 1234", Assert.Single(contact.Phones).PhoneNumber);
        Assert.Equal("mobile", contact.Phones[0].Label);
        Assert.Equal("ada@example.com", Assert.Single(contact.Emails).EmailAddress);
        Assert.Equal(2, _device.Contacts.Requests);

        // The synchronous variant waits in a modal loop.
        Assert.Equal("42", Device.Contacts.Pick()!.Id);

        _device.Contacts.Handler = () => Task.FromCanceled<Contact?>(new CancellationToken(true));
        Assert.Null(Run(Device.Contacts.PickContactAsync()));
    }

    [Fact]
    public void Contact_DisplayName_DefaultsToTheNameParts()
    {
        Contact contact = new() { NamePrefix = "Dr.", GivenName = "Grace", MiddleName = "B.", FamilyName = "Hopper" };
        Assert.Equal("Dr. Grace B. Hopper", contact.DisplayName);
        contact.DisplayName = "Amazing Grace";
        Assert.Equal("Amazing Grace", contact.ToString());
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Biometrics
    // -----------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(BiometricAvailability.Available, BiometricResult.Succeeded)]
    [InlineData(BiometricAvailability.NotEnrolled, BiometricResult.NotEnrolled)]
    [InlineData(BiometricAvailability.Lockout, BiometricResult.Lockout)]
    [InlineData(BiometricAvailability.NotAvailable, BiometricResult.NotAvailable)]
    public void Authentication_ReportsAvailabilityAndResult(BiometricAvailability availability, BiometricResult expected)
    {
        _device.Authentication.Availability = availability;
        _device.Authentication.Kind = BiometricKind.Face;
        Assert.True(Device.Authentication.IsSupported);
        Assert.Equal(availability, Device.Authentication.Availability);
        Assert.Equal(availability == BiometricAvailability.Available, Device.Authentication.IsAvailable);
        Assert.Equal(BiometricKind.Face, Device.Authentication.Kind);
        Assert.Equal(expected, Run(Device.Authentication.AuthenticateAsync("Unlock your notes", "Notes")));
        Assert.Equal("Unlock your notes", _device.Authentication.Requests[0].Reason);
        Assert.Equal("Notes", _device.Authentication.Requests[0].Title);
    }

    [Fact]
    public void Authentication_CancellationToken_DismissesThePrompt()
    {
        _device.Authentication.Handler = async (request, token) =>
        {
            await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
            return BiometricResult.Succeeded;
        };
        using CancellationTokenSource cancel = new();
        Task<BiometricResult> task = Device.Authentication.AuthenticateAsync(new BiometricRequest("Pay") { AllowDeviceCredential = true }, cancel.Token);
        DoEvents();
        Assert.False(task.IsCompleted);
        cancel.Cancel();
        Assert.Equal(BiometricResult.Canceled, Run(task));
        Assert.True(_device.Authentication.Requests[0].AllowDeviceCredential);

        _device.Authentication.Handler = (_, _) => Task.FromResult(BiometricResult.Failed);
        Assert.False(Device.Authentication.Authenticate("Title", "Reason"));
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Barcode scanner
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void BarcodeScanner_WithoutADecoder_IsNotSupported_WhenThePlatformNeedsOne()
    {
        Assert.True(Device.BarcodeScanner.NeedsDecoder);
        Assert.False(Device.BarcodeScanner.IsSupported);
        PlatformNotSupportedException error = Assert.Throws<PlatformNotSupportedException>(() => { _ = Device.BarcodeScanner.ScanAsync(); });
        Assert.Contains("Decoder", error.Message);

        // A platform with its own reader (iOS) does not need one.
        _device.BarcodeScanner.NeedsDecoder = false;
        Assert.True(Device.BarcodeScanner.IsSupported);

        // No camera: not supported.
        _device.BarcodeScanner.HasCamera = false;
        Assert.False(Device.BarcodeScanner.IsSupported);
        Assert.Throws<PlatformNotSupportedException>(() => { _ = Device.BarcodeScanner.ScanAsync(); });
    }

    [Fact]
    public void BarcodeScanner_HandsTheFramesToTheDecoder_AndReturnsTheFirstCode()
    {
        DarkCornerDecoder decoder = new();
        Device.BarcodeScanner.Decoder = decoder;
        Assert.True(Device.BarcodeScanner.IsSupported);
        _device.BarcodeScanner.Frames.AddRange([Frame(200), Frame(255), Frame(10, 8, 6), Frame(0)]);

        BarcodeResult? result = Run(Device.BarcodeScanner.ScanAsync(BarcodeFormat.QrCode, "Scan the ticket"));
        Assert.Equal("dark 8x6", result!.Text);
        Assert.Equal(3, decoder.Frames.Count);
        PlatformBarcodeScanRequest request = Assert.Single(_device.BarcodeScanner.Requests);
        Assert.Same(decoder, request.Decoder);
        Assert.Equal(BarcodeFormat.QrCode, request.Formats);
        Assert.Equal("Scan the ticket", request.Prompt);

        // No code in the frames, then the user closes the scanner: null.
        Assert.Null(Run(Device.BarcodeScanner.ScanAsync(BarcodeFormat.Ean13)));
        Assert.Throws<ArgumentException>(() => { _ = Device.BarcodeScanner.ScanAsync(BarcodeFormat.None); });
    }

    [Fact]
    public void BarcodeScanner_Cancellation_CompletesWithNull()
    {
        Device.BarcodeScanner.Decoder = new DarkCornerDecoder();
        _device.BarcodeScanner.Handler = async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
            return null;
        };
        using CancellationTokenSource cancel = new();
        Task<BarcodeResult?> task = Device.BarcodeScanner.ScanAsync(cancellationToken: cancel.Token);
        DoEvents();
        cancel.Cancel();
        Assert.Null(Run(task));
    }

    [Fact]
    public void BarcodeScanner_DecodeImage_UsesTheSystemReader_WhenThePlatformHasOne()
    {
        string path = Path.Combine(_device.FileSystem.CacheDirectory, "code.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [1, 2, 3]);
        _device.BarcodeScanner.NeedsDecoder = false;
        _device.BarcodeScanner.ImageHandler = (file, formats) => Task.FromResult<IReadOnlyList<BarcodeResult>>(
            [new BarcodeResult(Path.GetFileName(file), BarcodeFormat.QrCode), new BarcodeResult("2", BarcodeFormat.Ean13)]);
        IReadOnlyList<BarcodeResult> results = Run(Device.BarcodeScanner.DecodeImageAsync(path));
        Assert.Equal(["code.png", "2"], results.Select(r => r.Text));
        Assert.Throws<FileNotFoundException>(() => { _ = Device.BarcodeScanner.DecodeImageAsync(path + ".missing"); });
    }

    [Fact]
    public void BarcodeLuminanceImage_FromBitmap_IsGrayscale_AndTransparentIsWhite()
    {
        using Bitmap bitmap = new(3, 1, PixelFormat.Format32bppArgb);
        bitmap.SetPixel(0, 0, Color.Black);
        bitmap.SetPixel(1, 0, Color.FromArgb(255, 255, 0, 0));
        bitmap.SetPixel(2, 0, Color.Transparent);
        BarcodeLuminanceImage image = BarcodeLuminanceImage.FromBitmap(bitmap);
        Assert.Equal(0, image.Luminance[0]);
        Assert.Equal(76, image.Luminance[1]);
        Assert.Equal(255, image.Luminance[2]);
        Assert.Equal(3, image.RowStride);
        Assert.Throws<ArgumentException>(() => new BarcodeLuminanceImage(new byte[10], 4, 3));
    }

    // -----------------------------------------------------------------------------------------------------------------
    // E-mail, SMS, dialer, maps
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Email_GoesToTheComposer_WithAttachmentsFromStreams()
    {
        Assert.True(Device.Email.IsComposeSupported);
        Assert.True(Run(Device.Email.ComposeAsync("Hello", "Body", "a@example.com", "b@example.com")));
        EmailMessage first = _device.Email.Messages[0];
        Assert.Equal(["a@example.com", "b@example.com"], first.To);
        Assert.Equal("Hello", first.Subject);

        Device.Email.Compose(new EmailMessage("Report", "<b>Hi</b>") { BodyFormat = EmailBodyFormat.Html }, new Dictionary<string, Stream> { ["report.csv"] = new MemoryStream([65, 66]) });
        DoEvents();
        EmailMessage second = _device.Email.Messages[1];
        EmailAttachment attachment = Assert.Single(second.Attachments);
        Assert.Equal("report.csv", attachment.FileName);
        Assert.Equal("text/csv", attachment.ContentType);
        Assert.Equal([65, 66], File.ReadAllBytes(attachment.FullPath));
        Assert.StartsWith(_device.FileSystem.CacheDirectory, attachment.FullPath);

        // A missing attachment fails before the composer.
        Assert.Throws<FileNotFoundException>(() => { _ = Device.Email.ComposeAsync(new EmailMessage { Attachments = { new EmailAttachment("/no/such/file.txt") } }); });

        _device.Email.Handler = _ => Task.FromCanceled<bool>(new CancellationToken(true));
        Assert.False(Run(Device.Email.ComposeAsync("x", "y")));
    }

    [Fact]
    public void Email_MailtoLink_HasRecipientsSubjectAndBody()
    {
        EmailMessage message = new("Hello & welcome", "Line 1\nLine 2", "ada@example.com", "bob@example.com")
        {
            Cc = ["cc@example.com"],
            Bcc = ["hidden@example.com"],
        };
        Assert.Equal(
            "mailto:ada@example.com,bob@example.com?cc=cc%40example.com&bcc=hidden%40example.com&subject=Hello%20%26%20welcome&body=Line%201%0ALine%202",
            message.ToMailtoLink());
        Assert.Equal("mailto:?subject=Hi", new EmailMessage { Subject = "Hi" }.ToMailtoLink());
        Assert.Equal("mailto:?", new EmailMessage().ToMailtoLink());
    }

    [Fact]
    public void Sms_GoesToTheComposer()
    {
        Assert.True(Device.Sms.IsSupported);
        Assert.True(Device.Sms.IsComposeSupported);
        Assert.True(Run(Device.Sms.ComposeAsync("On my way", "+1 555 0100", "+1 555 0101")));
        SmsMessage message = Assert.Single(_device.Sms.Messages);
        Assert.Equal("On my way", message.Body);
        Assert.Equal(["+1 555 0100", "+1 555 0101"], message.Recipients);

        Assert.Equal("sms:%2B15550100,555&body=Hi%20there", NTMapLinks.AppleSms(new SmsMessage("Hi there", "+15550100", "555")));
    }

    [Fact]
    public void PhoneDialer_OpensWithTheDialableCharacters()
    {
        Assert.True(Device.PhoneDialer.IsSupported);
        Assert.True(Run(Device.PhoneDialer.OpenAsync("+39 (02) 123-456 ext. *9#")));
        Assert.Equal("+3902123456*9#", Assert.Single(_device.PhoneDialer.Numbers));
        Assert.Throws<ArgumentException>(() => { _ = Device.PhoneDialer.OpenAsync("call me"); });
        Assert.Throws<ArgumentException>(() => { _ = Device.PhoneDialer.OpenAsync(" "); });

        _device.PhoneDialer.IsSupported = false;
        Assert.False(Device.PhoneDialer.IsSupported);
        Assert.False(Run(Device.PhoneDialer.OpenAsync("123")));
    }

    [Fact]
    public void Map_SendsCoordinatesOrAddress()
    {
        Assert.True(Run(Device.Map.OpenAsync(41.8902, 12.4922, new MapLaunchOptions { Name = "Colosseum" })));
        Assert.True(Run(Device.Map.OpenAsync(new Placemark { Thoroughfare = "Via Sacra", Locality = "Roma", PostalCode = "00186", CountryName = "Italy", FeatureName = "Forum" })));
        Assert.True(Device.Map.TryOpen(new Location(45.4642, 9.19), new MapLaunchOptions { NavigationMode = NavigationMode.Walking }));
        Assert.True(Run(Device.Map.OpenAsync(new Placemark { Location = new Location(1, 2), FeatureName = "Pin" })));

        PlatformMapRequest coordinates = _device.Map.Requests[0];
        Assert.Equal((41.8902, 12.4922, "Colosseum"), (coordinates.Latitude!.Value, coordinates.Longitude!.Value, coordinates.Name));
        PlatformMapRequest address = _device.Map.Requests[1];
        Assert.False(address.HasCoordinates);
        Assert.Equal("Via Sacra, 00186 Roma, Italy", address.Address);
        Assert.Equal("Forum", address.Name);
        Assert.Equal(NavigationMode.Walking, _device.Map.Requests[2].NavigationMode);
        Assert.Equal("Pin", _device.Map.Requests[3].Name);
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = Device.Map.OpenAsync(91, 0); });
    }

    [Fact]
    public void MapLinks_ForEachMapApplication()
    {
        PlatformMapRequest place = new() { Latitude = 41.8902, Longitude = 12.4922, Name = "Colosseo Roma" };
        PlatformMapRequest address = new() { Address = "1 Infinite Loop, Cupertino" };
        PlatformMapRequest drive = new() { Latitude = 41.8902, Longitude = 12.4922, NavigationMode = NavigationMode.Driving };

        Assert.Equal("geo:41.8902,12.4922?q=41.8902,12.4922(Colosseo%20Roma)", NTMapLinks.Geo(place).OriginalString);
        Assert.Equal("geo:0,0?q=1%20Infinite%20Loop%2C%20Cupertino", NTMapLinks.Geo(address).OriginalString);
        Assert.Null(NTMapLinks.GoogleNavigation(place));
        Assert.Equal("google.navigation:q=41.8902,12.4922&mode=d", NTMapLinks.GoogleNavigation(drive)!.OriginalString);

        Assert.Equal("https://maps.apple.com/?ll=41.8902,12.4922&q=Colosseo%20Roma", NTMapLinks.Apple(place).OriginalString);
        Assert.Equal("https://maps.apple.com/?address=1%20Infinite%20Loop%2C%20Cupertino", NTMapLinks.Apple(address).OriginalString);
        Assert.Equal("https://maps.apple.com/?daddr=41.8902,12.4922&dirflg=d", NTMapLinks.Apple(drive).OriginalString);

        Assert.Equal("https://www.google.com/maps/search/?api=1&query=41.8902%2C12.4922", NTMapLinks.Web(place).OriginalString);
        Assert.Equal("https://www.google.com/maps/dir/?api=1&destination=41.8902%2C12.4922&travelmode=driving", NTMapLinks.Web(drive).OriginalString);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Vibration and haptics
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Vibration_IsClampedTo5Seconds_AndCancels()
    {
        Assert.True(Device.Vibration.IsSupported);
        Device.Vibration.Vibrate();
        Device.Vibration.Vibrate(TimeSpan.FromSeconds(30));
        Device.Vibration.Cancel();
        Assert.Equal([TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(5)], _device.Vibration.Vibrations);
        Assert.Equal(1, _device.Vibration.Cancellations);
        Assert.Throws<ArgumentOutOfRangeException>(() => Device.Vibration.Vibrate(-1));

        // A device without a motor (iPad): not supported.
        _device.Vibration.IsSupported = false;
        Assert.False(Device.Vibration.IsSupported);
        Assert.Throws<PlatformNotSupportedException>(() => Device.Vibration.Vibrate(10));
    }

    [Fact]
    public void HapticFeedback_GoesToThePlatform()
    {
        Assert.True(Device.HapticFeedback.IsSupported);
        Device.HapticFeedback.Perform(HapticFeedbackType.Click);
        Device.HapticFeedback.Perform(HapticFeedbackType.Success);
        Assert.Equal([HapticFeedbackType.Click, HapticFeedbackType.Success], _device.HapticFeedback.Performed);
        _device.HapticFeedback.IsSupported = false;
        Assert.Throws<PlatformNotSupportedException>(() => Device.HapticFeedback.Perform(HapticFeedbackType.Heavy));
    }
}
