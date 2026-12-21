# Native mobile features (iOS and Android)

Features of iOS and Android apps that can only be provided by the operating system: system pickers and sheets,
hardware, OS services, and app lifecycle integration. WinForms-NT draws all the UI itself; these features need a
**native bridge** in the platform packages (`System.Windows.Forms.Android`, `System.Windows.Forms.iOS`).

## Proposed shape

- A static `Device` entry point with one module per area, using the same module and member names as
  **Wisej.NET Hybrid** (`Wisej.Hybrid.Device`: `Device.Battery`, `Device.Email`, `Device.Launcher`, `Device.Media`,
  `Device.Permissions`, ... and extensions such as Authentication, DocumentScanner, MLKit), so code moves between
  Wisej.NET Hybrid and WinForms-NT unchanged.
- The core declares the modules as interfaces (`IPlatform` capabilities, null when unsupported); each platform package
  implements them. `Device.<Module>.IsSupported` + `Device.Permissions` + async methods that complete with a result or
  a cancellation, never blocking the WinForms UI thread (the Android package already runs WinForms on its own thread).
- Where Windows Forms already has an API, the native feature backs it instead of adding a new one (column
  "WinForms API").
- Desktop column: what Windows/macOS/Linux can provide, so the same API works there when it makes sense.

Priority: **P1** most apps need it, **P2** common, **P3** specialized.

**Status:** the first batch is implemented on Android and iOS (namespace `System.Windows.Forms.Devices`): see
[Batch 1](#batch-1-implemented-android) for the API, the Android mechanisms, the app setup and what is left, and
[Batch 1 on iOS](#batch-1-on-ios) for the iOS mechanisms and their verification in the simulator. The second batch
(contacts, biometrics, barcode scanner, e-mail, SMS, dialer, maps, vibration, haptics) is described in
[Batch 2](#batch-2-contacts-biometrics-barcodes-communication-haptics).

## 1. System pickers and sheets

| Feature | Android | iOS | WinForms API / module | Desktop | Pri |
|---|---|---|---|---|---|
| Share sheet (text, URL, files, images) | `Intent.ACTION_SEND(_MULTIPLE)` + chooser, FileProvider | `UIActivityViewController` | `Device.Share` | Windows share UI (DataTransferManager), macOS `NSSharingServicePicker` | P1 |
| Contact picker | `ACTION_PICK` on `ContactsContract` | `CNContactPickerViewController` | `Device.Contacts.PickContactAsync` | — | P1 |
| Contacts read/write (with permission) | `ContactsContract` provider | `CNContactStore` | `Device.Contacts` | Windows/macOS contacts APIs | P3 |
| Photo/video picker | Photo Picker (`PickVisualMedia`) | `PHPickerViewController` | `Device.Media.PickPhotoAsync` / `OpenFileDialog` with image filters | file dialog | P1 |
| Camera capture (photo/video) | `ACTION_IMAGE_CAPTURE` / CameraX | `UIImagePickerController` (camera) | `Device.Media.CapturePhotoAsync` | Windows camera UI | P1 |
| Document/file picker (open, save, folder) | Storage Access Framework (`ACTION_OPEN_DOCUMENT`, `CREATE_DOCUMENT`, `OPEN_DOCUMENT_TREE`) | `UIDocumentPickerViewController` | `OpenFileDialog`, `SaveFileDialog`, `FolderBrowserDialog` (native on mobile instead of the managed dialog) | managed dialogs today | P1 |
| Date / time picker | `DatePickerDialog`, `TimePickerDialog` (Material) | `UIDatePicker` (inline/wheels, in a sheet) | `DateTimePicker` drop-down → native sheet (`DateTimePicker.NativePicker` opt-in) | — | P1 |
| Single choice / action sheet | `AlertDialog` list, bottom sheet | `UIAlertController(.actionSheet)` | `ComboBox` drop-down and `ContextMenuStrip` → native sheet (opt-in) | — | P2 |
| Alerts / confirm | `AlertDialog` | `UIAlertController(.alert)` | `MessageBox` (opt-in native) | native MessageBox (Win32) | P2 |
| Color picker | — (no system picker) | `UIColorPickerViewController` | `ColorDialog` (native on iOS) | Windows/macOS color panels | P3 |
| Font picker | — | `UIFontPickerViewController` | `FontDialog` (native on iOS) | — | P3 |
| Print | `PrintManager` | `UIPrintInteractionController` | `PrintDocument` backend (PDF → system print UI), `PrintDialog` | CUPS / spooler | P2 |
| Email composer | `ACTION_SENDTO mailto:` | `MFMailComposeViewController` | `Device.Email.ComposeAsync` | `mailto:` via `OpenUri` | P2 |
| SMS composer | `ACTION_SENDTO smsto:` | `MFMessageComposeViewController` | `Device.Sms` | — | P3 |
| Phone dialer | `ACTION_DIAL` | `tel:` URL | `Device.PhoneDialer` | — | P3 |
| Maps / navigation | `geo:` / Google Maps intents | `MKMapItem.openInMaps`, `maps:` URL | `Device.Map.OpenAsync` | browser URL | P2 |
| Open URL / other app, can-open check | `Intent.ACTION_VIEW`, package visibility | `UIApplication.open`, `canOpenURL` (LSApplicationQueriesSchemes) | `Device.Launcher` (backs `Process.Start(url)`/`Help.ShowHelp`, `IPlatform.OpenUri` exists) | ShellExecute / `open` / `xdg-open` | P1 |
| In-app browser | Custom Tabs | `SFSafariViewController` | `Device.Browser.OpenAsync` | default browser | P2 |
| App store review prompt | Play In-App Review API | `SKStoreReviewController` / `AppStore.requestReview` | `Device.AppReview` | — | P3 |

## 2. Input

| Feature | Android | iOS | WinForms API / module | Pri |
|---|---|---|---|---|
| Soft keyboard types (number, decimal, phone, email, URL, password) and return key label (Done/Next/Search/Send) | `InputType`, `imeOptions` | `UIKeyboardType`, `returnKeyType` | inferred from the control (NumericUpDown → numeric, `PasswordChar` → password, MaskedTextBox mask); explicit `TextBox.KeyboardType` extension | P1 |
| Autocorrect, autocapitalize, spell check | `InputType` flags | `UITextInputTraits` | per TextBox (default off for code-like fields) | P2 |
| Autofill (passwords, OTP codes, addresses) | Autofill framework (`autofillHints`) | `textContentType` (`.oneTimeCode`, `.username`, `.password`...) | `TextBox.AutofillHint` | P2 |
| Native text selection handles, magnifier, edit menu (cut/copy/paste/share/look up) | `ActionMode`, selection handles | `UIEditMenuInteraction`, `UITextInteraction` | TextBox on touch (today: managed selection, no native menu) | P2 |
| Hardware keyboard, game controller, stylus (pressure, tilt, hover) | `KeyEvent`, `MotionEvent` tool type | `UIPress`, `UITouch.force`, Apple Pencil | mouse/pen events | P3 |
| Speech to text / dictation | `SpeechRecognizer`, keyboard mic | `SFSpeechRecognizer`, keyboard mic | `Device.Speech.RecognizeAsync` | P3 |
| Text to speech | `TextToSpeech` | `AVSpeechSynthesizer` | `Device.TextToSpeech` | P3 |

## 3. Device hardware and sensors

| Feature | Android | iOS | Module | Pri |
|---|---|---|---|---|
| Location (one-shot, continuous, permission levels) | Fused Location Provider | `CLLocationManager` | `Device.Geolocation` | P1 |
| Geofencing / significant location changes | `GeofencingClient` | `CLCircularRegion` monitoring | `Device.Geolocation` | P3 |
| Geocoding / reverse geocoding | `Geocoder` | `CLGeocoder` | `Device.Geocoding` | P3 |
| Barcode / QR scanning | ML Kit barcode, CameraX | `VNDetectBarcodesRequest`, `DataScannerViewController` | `Device.BarcodeScanner` (Wisej MLKit extension) | P1 |
| Document scanner (edge detection, multi-page) | ML Kit Document Scanner | `VNDocumentCameraViewController` | `Device.DocumentScanner` (Wisej extension) | P2 |
| Text recognition (OCR) | ML Kit Text Recognition | Vision `VNRecognizeTextRequest`, Live Text | `Device.TextRecognition` (Wisej MLKit) | P2 |
| Camera preview inside a form | CameraX `PreviewView` | `AVCaptureVideoPreviewLayer` | a `CameraView` control (native view over the surface, like WebBrowser) | P3 |
| Biometric authentication | `BiometricPrompt` | LocalAuthentication (`LAContext`: Face ID / Touch ID) | `Device.Authentication` (Wisej extension) | P1 |
| NFC read/write | `NfcAdapter` | Core NFC (`NFCNDEFReaderSession`) | `Device.Nfc` | P3 |
| Bluetooth LE | `BluetoothLeScanner`, GATT | Core Bluetooth | `Device.Bluetooth` (Wisej extension, WIP) | P3 |
| USB / serial accessories | `UsbManager` | External Accessory (MFi) | `Device.Usb` (Wisej, WIP) | P3 |
| Accelerometer, gyroscope, magnetometer, compass, barometer | `SensorManager` | Core Motion (`CMMotionManager`, `CMAltimeter`) | `Device.Sensors` | P3 |
| Device orientation lock / current orientation | `setRequestedOrientation` | `supportedInterfaceOrientations` | `Device.Display.Orientation` | P2 |
| Flashlight | `CameraManager.setTorchMode` | `AVCaptureDevice.torchMode` | `Device.Flashlight` | P3 |
| Haptic feedback | `HapticFeedbackConstants`, `VibrationEffect` | `UIImpactFeedbackGenerator`, `UINotificationFeedbackGenerator` | `Device.HapticFeedback` (Wisej) | P2 |
| Vibration | `Vibrator` | `AudioServicesPlaySystemSound(kSystemSoundID_Vibrate)` | `Device.Vibration` (Wisej) | P3 |
| Battery level / charging / power saving | `BatteryManager`, `PowerManager.isPowerSaveMode` | `UIDevice.batteryLevel/State`, Low Power Mode | `Device.Battery` (Wisej) | P3 |
| Keep screen on, brightness | `FLAG_KEEP_SCREEN_ON`, window brightness | `isIdleTimerDisabled`, `UIScreen.brightness` | `Device.Display` | P2 |
| Screenshot / screen-recording prevention (secure screens) | `FLAG_SECURE` | blur on `sceneWillResignActive`, `isCaptured` | `Form.NTSecure` extension | P2 |

## 4. OS services

| Feature | Android | iOS | Module | Pri |
|---|---|---|---|---|
| Runtime permissions (request, status, rationale, open settings) | `ActivityCompat.requestPermissions`, `shouldShowRequestPermissionRationale` | per framework (`AVCaptureDevice.requestAccess`, `CLLocationManager`...), app settings URL | `Device.Permissions` (Wisej) | P1 |
| Local notifications (scheduled, actions, badges) | `NotificationManager`, channels, `AlarmManager` | `UNUserNotificationCenter` | `Device.LocalNotification` (Wisej); `NotifyIcon.ShowBalloonTip` on mobile | P1 |
| Push notifications | Firebase Cloud Messaging (pluggable provider, not bundled) | APNs (`registerForRemoteNotifications`) | `Device.PushNotifications` (done, see [Push notifications](#push-notifications)) | P2 |
| Secure storage (tokens, secrets) | Android Keystore + EncryptedSharedPreferences | Keychain | `Device.SecureStorage` | P1 |
| App preferences | `SharedPreferences` / DataStore | `UserDefaults` | `Device.Preferences`; backs `Application.UserAppDataRegistry`-style settings | P2 |
| File system locations (app data, cache, documents, shared media) | `Context.filesDir/cacheDir`, MediaStore | sandbox containers, `FileManager` URLs | `Device.FileSystem` (Wisej); backs `Application.UserAppDataPath`, `Environment.SpecialFolder` | P1 |
| Network status, metered connection, changes | `ConnectivityManager` | `NWPathMonitor` | `Device.Connectivity` (Wisej network events) | P2 |
| Background tasks / work scheduling | WorkManager, foreground services | `BGTaskScheduler`, background modes | `Device.BackgroundTasks` | P3 |
| Sign in with Apple / Google, OAuth | Credential Manager, Custom Tabs | `ASAuthorizationController`, `ASWebAuthenticationSession` | `Device.WebAuthenticator` | P2 |
| Passkeys | Credential Manager | `ASAuthorizationPlatformPublicKeyCredentialProvider` | `Device.Passkeys` (Wisej has a Passkey component for web) | P3 |
| Payments / in-app purchases | Google Play Billing | StoreKit 2 | `Device.InAppPurchases` | P3 |
| Wallet passes | Google Wallet API | PassKit | `Device.Wallet` | P3 |
| Calendar events (add, read) | `CalendarContract`, insert intent | EventKit, `EKEventEditViewController` | `Device.Calendar` | P3 |
| Health data | Health Connect | HealthKit | `Device.Health` | P3 |
| Clipboard (rich: images, URLs, sensitive flag, paste permission prompt) | `ClipboardManager`, `EXTRA_IS_SENSITIVE` | `UIPasteboard`, `UIPasteControl` | `Clipboard` (text done in the Android package; images/URIs to add) | P1 |
| Device info (model, OS version, idiom phone/tablet, locale, time zone) | `Build`, `Configuration` | `UIDevice`, `traitCollection` | `Device.Info` / `Device.Versioning` (Wisej) | P2 |
| Accessibility services (screen readers, larger text, reduced motion, high contrast) | `AccessibilityNodeInfo` (TalkBack), font scale | `UIAccessibility` (VoiceOver), Dynamic Type | AccessibleObject → native accessibility tree; `SystemInformation` settings | P1 (store requirement in many contexts) |

## 5. App and lifecycle integration

| Feature | Android | iOS | Module / API | Pri |
|---|---|---|---|---|
| Deep links / universal links / custom URL schemes | intent filters, App Links | `application(_:open:)`, Universal Links | `Device.AppLinks.LinkReceived` event, `Environment.GetCommandLineArgs` equivalent | P1 |
| Receiving shared content (share target) | `ACTION_SEND` intent filter | Share Extension (separate target) | `Device.Share.Received` event | P2 |
| App shortcuts (long-press icon menu) | `ShortcutManager` | `UIApplicationShortcutItem` (Home Screen quick actions) | `Device.AppShortcuts` | P3 |
| Home screen widgets | App Widgets (RemoteViews / Glance) | WidgetKit (SwiftUI only) | out of scope for WinForms rendering; data hand-off API | P3 |
| Status bar / navigation bar appearance (color, light/dark icons, hidden), edge-to-edge, safe areas (notch, home indicator) | `WindowInsetsController`, edge-to-edge | `preferredStatusBarStyle`, `safeAreaInsets` | `Device.StatusBar` (Wisej); `Form.Padding` from safe-area insets, `Screen.WorkingArea` | P1 |
| App icon badge | launcher badges (notification dots) | `UNUserNotificationCenter.setBadgeCount` | `Device.Badge` | P3 |
| Picture in picture | `enterPictureInPictureMode` | `AVPictureInPictureController` | `Device.PictureInPicture` | P3 |
| Multi-window / split view / external display | multi-window, `Presentation` | multiple scenes, `UIScreen` external | multiple `Form`s → multiple windows/scenes | P3 |
| Back gesture / back button | `OnBackPressedDispatcher`, predictive back | swipe back (navigation controller) | done on Android (closes popup/dialog/form); iOS: edge-swipe → same | P1 |
| Lifecycle (pause/resume, low memory, terminate) | Activity lifecycle, `onTrimMemory` | `UIApplicationDelegate`/scene lifecycle, memory warnings | `Application` events (done on Android); `Device.Lifecycle.LowMemory` | P1 |
| App update check / in-app updates | Play In-App Updates | — (App Store) | `Device.AppUpdates` | P3 |

## 6. Native views inside a form

Controls whose content must be a native view placed over the WinForms-NT surface (the WebBrowser model:
`IPlatformWebView` with bounds and clipping):

| Control | Android | iOS | Pri |
|---|---|---|---|
| `WebBrowser` | `android.webkit.WebView` | `WKWebView` | done (Android verified on the emulator, iOS on CI; docs/WEBBROWSER.md) |
| Map view (native maps instead of tiles) | Google Maps SDK `MapView` | MapKit `MKMapView` | P2 (the modern `MapView` could use it) |
| Camera preview / scanner view | CameraX `PreviewView` | `AVCaptureVideoPreviewLayer` | P3 |
| Video player | `ExoPlayer` (Media3) | `AVPlayerViewController` | P3 |
| Ads / third-party SDK views | SDK views | SDK views | P3 |

## Batch 1: implemented (Android)

The first batch is implemented in the core (`System.Windows.Forms`, no native calls) and in
`System.Windows.Forms.Android`, and verified on an API 28 phone emulator (see "Verification" below). The iOS
implementation is described in [Batch 1 on iOS](#batch-1-on-ios).

### API

Namespace **`System.Windows.Forms.Devices`** (not `System.Windows.Forms`, so that `Location`, `PermissionStatus`,
`FileResult`... do not clash with application types; the `Device.Module.Member` shape of Wisej.NET Hybrid is kept):

```csharp
using System.Windows.Forms.Devices;

if (Device.Valid) { ... }                                   // a platform with native device features (mobile)
FileResult? photo = await Device.Media.PickPhotoAsync();    // null: the user cancelled
await Device.Sharing.ShareTextAsync("Title", "Hello");
Device.StatusBar.BackColor = Color.SteelBlue;
```

- `Device` (static): `Valid`, and one module per area. Each module has `IsSupported`. Modules are public sealed
  classes named like the Wisej.NET Hybrid ones (`DevicePermissions`, `DeviceLauncher`, `DeviceSharing`...).
- Asynchronous members return tasks that complete **on the WinForms UI thread**; a user cancellation completes them
  with `null`/`false`/an empty list, never an exception (platform errors are rethrown). They never block the UI thread:
  on Android the native work runs on the Android main thread or the thread pool. Synchronous variants that wait for the
  user (`Permissions.Request`, `Media.PickPhoto`, `Geolocation.GetLocation`, `Launcher.Open`) run a modal loop like
  `ShowDialog`.
- Platform contract: `IPlatform.Device` returns an `IPlatformDevice` (`Platform/IPlatformDevice.cs`) with one interface
  per module (`IPlatformPermissions`, `IPlatformMedia`, `IPlatformFilePicker`, `IPlatformDateTimePicker`...), each
  `null` when the platform does not have it; unsolicited events (deep links, tapped notifications) go through
  `PlatformDeviceEvents`. The headless platform has scriptable fakes (`HeadlessDevice`, set `HeadlessPlatform.Device`).

| Module / API | Members | Android implementation | Desktop (no platform module) |
|---|---|---|---|
| `Device.Permissions` | `Check(type)`, `RequestAsync(type)`/`Request(type)`, `ShouldShowRationale(type)`, `OpenAppSettings()`; `PermissionType` (Wisej names + `Notifications`), `PermissionStatus` (Unknown/Denied/Disabled/Granted/Restricted/Limited) | `checkSelfPermission`, `requestPermissions` (result through `WinFormsActivity.OnRequestPermissionsResult`), rationale, app details settings; mapping per API level (media permissions on 33+, POST_NOTIFICATIONS); a permission missing from the manifest is Denied (logged); never asked is Unknown | `Unknown` |
| `Device.Launcher` | `CanOpenAsync(url)`, `Open(url)`/`OpenAsync`/`TryOpenAsync`, `OpenFileAsync(path)`, `Open(title, fileName, bytes)` | `ACTION_VIEW` (`resolveActivity`; Android 11+ needs `<queries>`), files through `WinFormsFileProvider` and a chooser | `IPlatform.OpenUri`, else `Process.Start` (shell) |
| `Device.Sharing` (alias `Device.Share`) | `ShareTextAsync(title, text)`, `ShareUriAsync`, `ShareFileAsync(title, path)`, `ShareFilesAsync(title, paths or IDictionary<string, Stream>)`; Wisej `ShareText`/`ShareUri`/`ShareFiles` | `ACTION_SEND`/`ACTION_SEND_MULTIPLE` in a chooser, `content://` URIs of `WinFormsFileProvider` with read grants (ClipData) | unsupported (throws) |
| `Device.Media` | `PickPhotoAsync()`, `PickVideoAsync()`, `PickMultipleAsync(photos, videos, max)`, `CapturePhotoAsync()`, `CaptureVideoAsync()`, `CaptureSupported`, `PickPhoto()`/`CapturePhoto()`; `FileResult` (`FullPath`, `FileName`, `ContentType`, `Length`, `OpenRead()`, `ContentUri`) | Android 13+ Photo Picker (`ACTION_PICK_IMAGES`); earlier `ACTION_OPEN_DOCUMENT` with `image/*`/`video/*`; results copied to `cache/media`. Camera: `ACTION_IMAGE_CAPTURE`/`ACTION_VIDEO_CAPTURE` writing a cache file through the provider; CAMERA is requested first when the manifest declares it | unsupported (use `OpenFileDialog`) |
| `OpenFileDialog`, `SaveFileDialog`, `FolderBrowserDialog` | native picker unless `CommonDialog.UseNativeDialog = false` or `NativeUI.Dialogs = NativeUIMode.Nt` ([NATIVE-UI.md](NATIVE-UI.md)); `FileDialog.ContentUris`, `FolderBrowserDialog.SelectedUri` | Storage Access Framework: `ACTION_OPEN_DOCUMENT` (MIME types from the selected filter, multiple selection; documents copied to `cache/open`, so `FileName`/`OpenFile()` work), `ACTION_CREATE_DOCUMENT` (name from `FileName` + `DefaultExt`; `FileName` is a cache file whose writes are copied back to the document, `SaveFileDialog.OpenFile()` writes the document directly), `ACTION_OPEN_DOCUMENT_TREE` (persisted grant; `SelectedPath` is the file system path for primary storage and Downloads, else the tree URI). `FileOk` is raised as with the managed dialog | managed dialogs |
| `DateTimePicker` | `NativePicker` (default `true`), `NativeUI.DateTimePicker` | the drop-down button (and a tap on the field) opens `DatePickerDialog`, then `TimePickerDialog` when the format has time fields (a time-only format opens the time picker; 24 h unless the format has `h`/`tt`); `MinDate`/`MaxDate` limit the picker; `DropDown`, `ValueChanged`, `CloseUp` as with the calendar | month calendar |
| Soft keyboard | `TextBoxBase.KeyboardType` (`SoftKeyboardType`: Default/Text/Number/Decimal/Phone/Email/Url/Password/Search), `ReturnKey` (`SoftKeyboardReturnKey`: Default/Done/Next/Go/Search/Send), `AutoCorrect`, `AutoCapitalize`, `AutofillHint` (`AutofillHint`); `IPlatformWindow.SetTextInputOptions(PlatformTextInputOptions)` | `EditorInfo.inputType`/`imeOptions` of the input connection, restarted when the focused editor's options change. Inferred: password boxes, `NumericUpDown` (number or decimal pad, signed when `Minimum < 0`), digit masks (number or phone pad), autofill hints. Next moves to the next control (Tab), Done presses Enter and hides the keyboard, Go/Search/Send press Enter. Autofill: `View.setAutofillHints` on the view; filled values replace the focused text | ignored |
| `Device.StatusBar` | `BackColor`, `TextColor` (`StatusBarTextColor.Black/White`, default from the color's luminance), `Visible` | edge to edge (`SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN`, cutout `SHORT_EDGES`; opt out with `WinFormsActivity.EdgeToEdge`): the view draws the color under the transparent status bar; `LIGHT_STATUS_BAR`; `FULLSCREEN` hides it | keeps the values |
| Safe areas | `Screen.WorkingArea` (and the bounds of full-screen forms) is the safe area | `WindowInsets` (system bars and `DisplayCutout`) and the keyboard, through `NTSafeArea.WorkingArea`; updated on rotation, bar visibility and keyboard | unchanged |
| `Device.SecureStorage` | `Get`, `Set`, `Remove`, `RemoveAll`, `GetAsync`, `SetAsync` | AES-256-GCM key in the Android Keystore, base64(IV + ciphertext) in a private SharedPreferences file; values that cannot be decrypted (key lost) read as null | unsupported (no portable OS key store; throws) |
| `Device.Preferences` | `Get<T>(key, default, sharedName)`, `Set(key, value, sharedName)` (string, bool, int, long, double, float, decimal, DateTime, DateTimeOffset), `ContainsKey`, `Remove`, `Clear` | SharedPreferences (`winformsnt.preferences` or the shared name), invariant strings | JSON file `preferences[.name].json` in `Device.FileSystem.AppDataDirectory` |
| `Device.FileSystem` | `AppDataDirectory`, `CacheDirectory`, `MyDocuments`, `OpenAppPackageFile(Async)`, `AppPackageFileExists`, Wisej helpers (`ReadText`, `WriteBytes`, `GetFiles`...) | `getFilesDir`, `getCacheDir`, assets (`AndroidAsset` items) | `LocalApplicationData/<company>/<product>`, a temp folder, files next to the app |
| `Application.UserAppDataPath`, `LocalUserAppDataPath`, `CommonAppDataPath` | | under `AppDataDirectory` (one sandbox per app). `Environment.SpecialFolder` keeps the .NET for Android mapping (already under `files/`) | unchanged |
| `Device.Geolocation` | `GetLastKnownLocation(Async)`, `GetLocationAsync(GeolocationRequest, CancellationToken)`/`GetLocation`, `StartListeningForegroundAsync`, `StopListening`, `IsListening`, `LocationChanged`, `ListeningFailed`; `Location` (Wisej/MAUI members, `CalculateDistance`) | `LocationManager` (GPS for High/Best, else network; no Google Play Services), timeout, updates on the main looper, events on the UI thread; asks for LocationWhenInUse (approximate location, `Limited`, is accepted) | unsupported |
| `Device.LocalNotification` | `Show(title, body, data)`, `Schedule(title, body, dateTime, badge, data)` (return the id), `Cancel`, `CancelAll`, `CreateChannel`, `Presented`, `Responded` (a tap that started the app is delivered to the first handler) | notification manager, channel `winformsnt.default`; `AlarmManager` (exact when allowed) and `WinFormsNotificationReceiver` (posts even when the app is not running); a tap opens the launcher activity (`SINGLE_TOP`) with the notification extras and raises `Responded`. Small icon: the drawable `winformsnt_notification` when the app has one, else the app icon | unsupported |
| `NotifyIcon.ShowBalloonTip` | | posts a notification; a tap raises `BalloonTipClicked` | managed toast |
| `Device.AppLinks` | `LaunchUri`, `LastUri`, `LinkReceived` | `WinFormsActivity` reads `ACTION_VIEW` intents in `OnCreate` and `OnNewIntent` | no links |

### App setup (Android)

- **Deep links**: an intent filter on the activity, and `LaunchMode = LaunchMode.SingleTop` so that a link reaches the
  running activity (`OnNewIntent`):

  ```csharp
  [Activity(MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = WinFormsActivity.HandledConfigurationChanges)]
  [IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "myapp", DataHost = "open")]
  public sealed class MainActivity : WinFormsActivity { ... }
  ```

  Verified App Links (https) also need `AutoVerify = true` and `assetlinks.json` on the web site.
- **Permissions** the app uses go in its `AndroidManifest.xml` (`CAMERA`, `ACCESS_FINE_LOCATION`/`ACCESS_COARSE_LOCATION`,
  `POST_NOTIFICATIONS`, `READ_EXTERNAL_STORAGE` with `maxSdkVersion="32"`...); the package declares none.
- **Package visibility** (Android 11+): `CanOpenAsync` only sees the apps declared in `<queries>`.
- The package adds `org.winformsnt.WinFormsFileProvider` (authority `${applicationId}.winformsnt.files`, not exported,
  grants URI permissions) and `org.winformsnt.WinFormsNotificationReceiver` to the merged manifest (C# attributes).

### Verification

`samples/Gallery.Android` has a **Device** page (button "Device features ›", or
`adb shell am start -a android.intent.action.VIEW -d winformsnt://gallery/device`) with every module; results go to
its log and to logcat (tag `GalleryDevice`). On the API 28 emulator (1080x1920, software rendering): share sheet (text,
and a PNG through the provider), camera permission prompt and emulated camera capture shown in a PictureBox (the first
capture was cancelled by the camera app's own first-run flow and reported as cancelled), document picker fallback for
photos (single and multiple), `OpenFileDialog`/`SaveFileDialog` (written back to the document)/`FolderBrowserDialog`
through SAF, date and time pickers, location permission and `adb emu geo fix` (one shot and listening), a notification
now and one scheduled in 10 s with the app in the background (tap: `Responded` with the data), `NotifyIcon` balloon tip
(`BalloonTipClicked`), secure storage round trip, preferences kept across reinstalls, number/decimal/phone/e-mail/
password keyboards with Next and Done, status bar colors (white icons on dark colors), hidden status bar (the working
area grows), landscape safe area, cold and warm deep links. The emulator has no maps app: `geo:` reports
`CanOpen False` without error.

### Left for batch 2 and later

- Done in batch 2 (see below): contacts picker, biometrics, barcode scanner, e-mail/SMS/dialer/maps, vibration and
  haptics. Left: the browser module and the accessibility bridge.
- The Photo Picker path runs on API 33+ only (verified here on the API 28 fallback); the resizing of Wisej's
  `PickPhoto(maxWidth, maxHeight, quality)` is not implemented.
- `FolderBrowserDialog` on a non-primary tree returns the tree URI: an API to list and open the documents of a tree is
  missing.
- Share target (`Device.Sharing.Received`), notification actions and badges, the exact-alarm permission prompt of
  Android 12+. Push notifications: done with a pluggable provider (FCM is not bundled), see
  [Push notifications](#push-notifications).
- Android 15 enforced edge to edge (`WindowInsetsController`), navigation bar color, predictive back.
- Autofill: the view takes the hint of the focused text box; a virtual autofill structure (all the fields of a form at
  once) is not built.
- iOS: see [Batch 1 on iOS](#batch-1-on-ios).

## Batch 1 on iOS

`System.Windows.Forms.iOS` implements the same platform interfaces (`IOSDevice`; everything runs on the main thread,
which is the WinForms UI thread; system view controllers are presented by the root view controller; a sheet swiped away
or dismissed by `IOSPlatform.DismissPresented()` completes as cancelled). Verified in the iOS 26.5 simulator (iPhone 17
Pro and an iPad) by the smoke run of `samples/Gallery.iOS` in CI (`.github/workflows/ios.yml`): each sheet is
presented, captured with `xcrun simctl io screenshot` and cancelled; the results are checked by the run.

| Module / API | iOS implementation | Simulator |
|---|---|---|
| `Device.Permissions` | per framework: `AVCaptureDevice` (camera, microphone), `PHPhotoLibrary` (photos, `Limited`), `CLLocationManager` (when in use / always), `UNUserNotificationCenter`, `CNContactStore`, `EKEventStore` (calendar, reminders; write-only is `Limited`); storage, phone, SMS and flashlight need none (`Granted`). iOS asks once: after a denial `RequestAsync` returns `Denied` (only Settings can grant). A request whose `NS...UsageDescription` is missing from Info.plist is `Denied` without asking (iOS would terminate the app). `ShouldShowRationale` is always false; `OpenAppSettings` opens the app's Settings page | location `Granted` after `xcrun simctl privacy grant location`; camera, photos, notifications `Unknown` before asking; notification prompt shown |
| `Device.Launcher` | `canOpenURL` (schemes listed in `LSApplicationQueriesSchemes`), `open(_:options:)`; files: `UIDocumentInteractionController` preview, else the "open in" menu | `CanOpen` https and maps true; opening the app's own scheme delivers the link |
| `Device.Sharing` | `UIActivityViewController` with text, URL and file URLs (popover anchored at the view center on iPad); completes with whether an activity completed | share sheet shown, cancel returns false |
| `Device.Media` | `PHPickerViewController` (no permission; images/videos filter, selection limit; files copied to `Library/Caches/media`); camera: `UIImagePickerController` (`CaptureSupported` is false without a camera, as in the simulator) | photo picker shown, cancel returns null; `CaptureSupported` false |
| `OpenFileDialog`, `SaveFileDialog`, `FolderBrowserDialog` | `UIDocumentPickerViewController`: open with the filter's MIME types as `UTType`s (copies: `FileName` is a local path), save by exporting an empty file with the proposed name (`asCopy: false`: `FileName` is the document itself, security-scoped access kept), folders (`SelectedPath`, security-scoped access kept) | the three pickers shown (the save picker proposes `winformsnt-note`), cancel returns `Cancel` |
| `DateTimePicker` | `UIDatePicker` in a half-height sheet with Cancel/Done: inline calendar for dates (min/max dates), wheels for times (24 h by the format) | date and time sheets shown, cancel keeps the value |
| Soft keyboard | `UIKeyInput` + `UITextInputTraits` of `WinFormsView`: `keyboardType` (number pad, decimal pad, numbers and punctuation when signed, phone pad, e-mail, URL, web search), `returnKeyType`, `secureTextEntry`, auto-correction/spell checking, auto-capitalization, `textContentType` from `AutofillHint`, dark keyboard in dark mode | number pad, e-mail and password keyboards shown (Done key on the password box) |
| `Device.StatusBar` | style from `preferredStatusBarStyle` (dark/light content, by default from the color's luminance), `prefersStatusBarHidden`; the color is a layer under the bar (the top safe area inset) | blue strip with white text; hidden bar: the iPad working area grows by the bar (834x1158 to 834x1190), on a Face ID iPhone the safe area stays below the sensor housing |
| Safe areas | `View.SafeAreaInsets` and the keyboard frame give `Screen.WorkingArea` | iPhone 402x874 points at scale 3, insets 62/34: working area 402x778, 402x504 with the keyboard |
| `Device.SecureStorage` | Keychain generic passwords (service `<bundle id>.winformsnt`, `AfterFirstUnlockThisDeviceOnly`) | round trip OK (no entitlement needed in the simulator) |
| `Device.Preferences` | `NSUserDefaults` (standard, or a suite per shared name) | round trip OK |
| `Device.FileSystem`, `Application.UserAppDataPath` | `Library/Application Support`, `Library/Caches`, bundle files (`BundleResource`) | paths in the app container |
| `Device.Geolocation` | `CLLocationManager`: `requestLocation` with the request timeout, `startUpdatingLocation` for listening, when-in-use authorization asked when needed; `IsFromMockProvider` from `sourceInformation.isSimulatedBySoftware` | `xcrun simctl location set`: one-shot location and `LocationChanged` after a move, both reported as mock |
| `Device.LocalNotification` | `UNUserNotificationCenter`: immediate or time-interval trigger, banner also in the foreground (`Presented`), tap raises `Responded` (the delegate is installed while launching, so a tap that launched the app is delivered); the first notification asks for the authorization; no channels | authorization prompt shown (simctl cannot grant notifications: delivery is not verified in CI) |
| `NotifyIcon.ShowBalloonTip` | posts a local notification | not run |
| `Device.AppLinks` | custom URL schemes (`CFBundleURLTypes`): `application:openURL:options:` raises `LinkReceived`, the launch URL is `LaunchUri` | link delivered when the app opens its own scheme; `xcrun simctl openurl` shows iOS' "Open in ...?" confirmation first |

### App setup (iOS)

- Info.plist: `UILaunchScreen` (an empty dict is enough; without a launch screen iOS runs the app at a compatibility
  size), the orientations, `CFBundleURLTypes` for deep links, `LSApplicationQueriesSchemes` for `CanOpenAsync`, and the
  usage descriptions of the features used (`NSCameraUsageDescription`, `NSPhotoLibraryUsageDescription`,
  `NSLocationWhenInUseUsageDescription`, `NSContactsUsageDescription`...).
- Project: `MtouchLink=None` (WinForms uses reflection) and no `MtouchInterpreter`: full AOT, every assembly compiled by
  the Mono AOT compiler (it used to crash on `System.Private.Windows.Core`, which was interpreted, because
  `System.Formats.Nrbf` was missing from the iOS runtime pack; `Directory.Build.targets` adds it to iOS and Android apps
  that reference SDM, an app outside this repository adds `<PackageReference Include="System.Formats.Nrbf" Version="10.0.0" />`).
  See docs/ARCHITECTURE.md (iOS, AOT).
- Push notifications: the `aps-environment` entitlement and `remote-notification` in `UIBackgroundModes`, see
  [Push notifications](#push-notifications).

### Left on iOS

- Done since batch 1, verified in the simulator (iPhone and iPad): full `UITextInput` (marked text of CJK input methods
  shown underlined with the converted clause in bold, caret and selection rectangles for the candidate bar,
  autocorrection and dictation replacements) and the system edit menu on a long press (Cut, Copy, Paste, Select,
  Select All on the focused text box); full AOT (every assembly, no interpreter), see docs/ARCHITECTURE.md (iOS, AOT).
- Real devices: signing and provisioning (CI builds for the simulator only), the camera (`UIImagePickerController` is
  written but not run), running the ios-arm64 Release builds (built unsigned by CI), push notifications through APNs
  (see [Push notifications](#push-notifications)).
- Notifications: verified in the simulator (iPhone and iPad, run 25): permission granted with applesimutils
  (`simctl privacy` has no notifications service), `Presented` in the foreground, delivered to the notification center,
  a notification scheduled while the app is in the background delivered too. The tap on the banner could not be
  scripted (idb does not see the banner): `Responded` was raised through the notification center delegate with a
  response built by the test, which the log says. Badges.
- Deep link on a cold start: verified in the simulator (run 27). iOS 26 asks for a confirmation ("… wants to open …")
  even when another app opens the link, and the opening app's completion runs only once it is answered: the Northwind
  smoke run opens the gallery's link, idb presses Open while Northwind waits, and the gallery, not running before, starts
  with `LaunchUri` set, raises `LinkReceived` and opens its Device page (`tools/ios/coldlink.sh`).
- Universal links (associated domains), the scene life cycle (one window; no iPad multi-window).
- The save picker keeps the security-scoped access of the exported document for the life of the process.

## Batch 2: contacts, biometrics, barcodes, communication, haptics

Implemented in the core (`System.Windows.Forms.Devices`), on Android and on iOS. Module and member names follow
Wisej.NET Hybrid (`Device.Contacts.Pick`, `Device.Email.Compose(email, attachments)`, `Device.Sms.Compose`,
`Device.Map.TryOpen`, `Device.HapticFeedback.Perform`, `Device.Vibration.Vibrate(milliseconds)`/`Cancel`, the
Authentication extension's `Authenticate(title, reason)`, the `Contact`, `EmailMessage`, `SmsMessage`,
`MapLaunchOptions`, `Placemark` types); the asynchronous variants and the barcode scanner are WinForms-NT's.

```csharp
Contact? contact = await Device.Contacts.PickContactAsync();              // null: cancelled
BiometricResult result = await Device.Authentication.AuthenticateAsync("Unlock your notes");
Device.BarcodeScanner.Decoder = new MyZXingDecoder();                     // Android: no system barcode reader
BarcodeResult? code = await Device.BarcodeScanner.ScanAsync(BarcodeFormat.QrCode, "Scan the ticket");
await Device.Email.ComposeAsync(new EmailMessage("Report", "See attached", "boss@example.com") { Attachments = { new EmailAttachment(path) } });
await Device.Map.OpenAsync(41.8902, 12.4922, new MapLaunchOptions { Name = "Colosseum", NavigationMode = NavigationMode.Walking });
Device.HapticFeedback.Perform(HapticFeedbackType.Success);
```

| Module / API | Members | Android | iOS | Desktop |
|---|---|---|---|---|
| `Device.Contacts` | `PickContactAsync()`, `Pick()`; `Contact` (`Id`, `DisplayName`, name parts, `Phones`, `Emails` with labels, `PhotoPath`) | `ACTION_PICK` on `ContactsContract.Contacts` (the grant of the picked row: name and photo); phones, e-mails and name parts from the data table when the app declares `READ_CONTACTS` (requested before the picker opens); photo copied to `cache/contacts` | `CNContactPickerViewController` (out of process, no permission); keys checked with `isKeyAvailable`; localized labels; photo copied to `Library/Caches/contacts` | unsupported (throws) |
| `Device.Authentication` | `IsSupported`, `Kind` (`BiometricKind`: None/Fingerprint/Face/Iris), `Availability` (`BiometricAvailability`: Available/NotAvailable/NotEnrolled/Lockout), `IsAvailable`, `AuthenticateAsync(reason, title, token)`/`AuthenticateAsync(BiometricRequest, token)` → `BiometricResult` (Succeeded/Failed/Canceled/NotAvailable/NotEnrolled/Lockout), `Authenticate(title, reason)`; `BiometricRequest.AllowDeviceCredential` | `android.hardware.biometrics.BiometricPrompt` (Android 9+, no AndroidX; `NotAvailable` before); availability from `BiometricManager` (10+) or the fingerprint manager (9); manifest: `USE_BIOMETRIC` (+ `USE_FINGERPRINT` on 9). A failed match does not end the prompt: cancel after a failure is `Failed`; errors 7/9 are `Lockout`; the token cancels the `CancellationSignal` | `LAContext` (Face ID, Touch ID, Optic ID); `NSFaceIDUsageDescription` required for Face ID (`NotAvailable` without it); no "Enter Password" fallback unless `AllowDeviceCredential`; the token invalidates the context | `NotAvailable` (no exception: apps fall back to their own sign-in) |
| `Device.BarcodeScanner` | `IsSupported`, `NeedsDecoder`, `Decoder` (`IBarcodeDecoder`), `ScanAsync(formats, prompt, token)`/`Scan`, `DecodeImageAsync(path, formats)`; `BarcodeFormat` flags (QR, DataMatrix, Aztec, PDF417, EAN-13/8, UPC-A/E, Code 128/39/93, Codabar, ITF), `BarcodeResult`, `BarcodeLuminanceImage` | full-screen Camera2 preview (`SurfaceView` in a dialog, viewfinder, prompt, Cancel, back camera, aspect kept); `YUV_420_888` frames from an `ImageReader`, the luminance plane handed to the application decoder on the thread pool (frames that arrive during a decode are dropped); CAMERA requested first. **Needs an application decoder** (see below) | AVFoundation (`AVCaptureMetadataOutput` + `AVCaptureVideoPreviewLayer` in a full-screen controller with viewfinder, prompt and Cancel); pictures read by Vision (`VNDetectBarcodesRequest`); `NSCameraUsageDescription` | `ScanAsync` unsupported; `DecodeImageAsync` works with a registered decoder |
| `Device.Email` | `IsComposeSupported`, `ComposeAsync(EmailMessage)`/`ComposeAsync(subject, body, to...)`, `Compose(email, attachments as streams)`; `EmailMessage` (To/Cc/Bcc, subject, body, `BodyFormat`, `Attachments`), `ToMailtoLink()` | `ACTION_SENDTO` with the `mailto:` link and the extras; with attachments `ACTION_SEND(_MULTIPLE)` restricted to mail apps by a `mailto:` selector, files through `WinFormsFileProvider`; `<queries>` for `mailto` | `MFMailComposeViewController` (attachments, HTML) when a mail account exists, else the `mailto:` link | `mailto:` with the shell; attachments throw `PlatformNotSupportedException` |
| `Device.Sms` | `IsComposeSupported`, `ComposeAsync(SmsMessage)`/`(body, recipients...)`, `Compose(sms)` | `ACTION_SENDTO smsto:` + `sms_body` (no SMS permission) | `MFMessageComposeViewController`, else an `sms:` link when one can be opened | unsupported (throws) |
| `Device.PhoneDialer` | `IsSupported`, `OpenAsync(number)`, `Open(number)` (the dialable characters are kept: digits, `+*#,;`) | `ACTION_DIAL tel:` (no permission, the user places the call) | `tel:` (iOS asks to confirm the call); `LSApplicationQueriesSchemes` `tel` | `tel:` with the shell |
| `Device.Map` | `OpenAsync(lat, lon, options)`, `OpenAsync(Location/Placemark/address, options)`, `TryOpen(Location/Placemark)`; `MapLaunchOptions` (`Name`, `NavigationMode`) | `google.navigation:` for directions when Google Maps is installed, else `geo:` (any map app), else the Google Maps web page | Apple Maps universal link (`https://maps.apple.com/?ll=…&q=…`, `address=`, `daddr=…&dirflg=…`) | the Google Maps web page with the shell |
| `Device.Vibration` | `IsSupported`, `Vibrate(milliseconds = 500)` (0–5000), `Vibrate(TimeSpan)`, `Cancel()` | `Vibrator`/`VibrationEffect`; manifest `VIBRATE`; unsupported without a motor | `kSystemSoundID_Vibrate` (fixed ~0.4 s), iPhone only | unsupported (throws) |
| `Device.HapticFeedback` | `IsSupported`, `Perform(HapticFeedbackType)` (Click, LongPress, Light, Medium, Heavy, Selection, Success, Warning, Error) | `View.performHapticFeedback` (`CONFIRM`/`REJECT` on 11+); unsupported without a motor | `UIImpactFeedbackGenerator`, `UISelectionFeedbackGenerator`, `UINotificationFeedbackGenerator`, iPhone only | unsupported (throws) |
| `Device.AI` | `IsSupported`, `ModelName`, `ChatClient` (a `Microsoft.Extensions.AI` `IChatClient`), `GetStatusAsync()` → `AIModelStatus` (`Availability`: Available/Downloadable/Downloading/NotEnabled/DeviceNotEligible/NotSupported/Unknown, `Capabilities` flags), `DownloadModelAsync(progress, token)`, `AskAsync(prompt, instructions, token)` | Gemini Nano through ML Kit's GenAI Prompt API, with `GeminiNanoChatClient` of `Microsoft.Maui.Essentials.AI` (dotnet/maui-labs, preview; no .NET MAUI dependency); API 26+ (no module before) and an AICore device; text and image input, streaming, structured responses, tools on capable models; the model is downloaded only by `DownloadModelAsync` | Apple Intelligence (Foundation Models, iOS 26+): Swift-only, so `Native/NTAI` (a Swift framework built by the `XcodeProject` item, as Essentials.AI builds its bridge) exposes it to Objective-C and `IOSAI` calls it through the runtime; text, streaming, instructions, temperature, max tokens (tools, JSON schema and images throw `NotSupportedException`); the system manages the model | `IsSupported` false, `GetStatusAsync` reports `NotSupported`, `ChatClient` throws |

### Barcodes on Android: why a pluggable decoder

Android has no system barcode reader: ML Kit and the Google Code Scanner are Google Play Services libraries (AndroidX,
not available on every device, not used by this repository), and there is no scanner app to start with an intent on a
stock device. A managed QR decoder that reads camera frames reliably (binarization under uneven light, finder and
alignment patterns, perspective, the versions and masks, Reed-Solomon, the data modes) is a project of its own, and the
linear symbologies more so. So the platform package provides the camera part (the Camera2 preview, the frames, the
threading, cancellation and permission) and the application provides the decoding with `IBarcodeDecoder`
(`Decode(BarcodeLuminanceImage, BarcodeFormat)`: luminance bytes, width, height, row stride and the rotation of the
frame). `samples/Gallery.Android/GalleryBarcodes.cs` is an adapter over ZXing.Net (Apache 2.0, managed, a dependency of
the sample only: `PlanarYUVLuminanceSource` reads the Y plane in place). `Device.BarcodeScanner.IsSupported` is false on
Android until a decoder is registered. The same decoder reads pictures on every platform (`DecodeImageAsync`). iOS
reads codes with the system and ignores the decoder. VisionKit's `DataScannerViewController` (iOS 16+) is a Swift-only
class that .NET for iOS does not bind, so the iOS scanner uses AVFoundation's metadata output, which reads the same
symbologies on every iOS version.

### App setup (batch 2)

- Android manifest: `READ_CONTACTS` (contact details), `USE_BIOMETRIC` and `USE_FINGERPRINT` (Android 9), `VIBRATE`,
  `CAMERA` (scanner); `<queries>` for `SENDTO mailto`/`smsto`, `DIAL tel`, `VIEW google.navigation`/`https`
  (`IsComposeSupported`, `IsSupported` and the map app choice on Android 11+).
- iOS Info.plist: `NSFaceIDUsageDescription`, `NSCameraUsageDescription` (scanner); `LSApplicationQueriesSchemes`
  `mailto`, `sms`, `tel` (the fallbacks check them with `canOpenURL`).

### Verification (batch 2)

Android, API 28 emulator (software emulation, screenshots in `mobile-native-shots/batch2`): the contact permission
prompt and the Contacts picker, the picked contact with its two labelled phone numbers and e-mail (01-03); biometrics
`NotEnrolled`, then after enrolling a fingerprint in Settings the system prompt and `adb emu finger touch`: `Succeeded`
with the enrolled finger, `Failed` with another finger then Cancel, `Canceled`, `Lockout` after five wrong fingers
(04-09); a QR code generated by the sample and decoded from the picture by the ZXing.Net decoder (10); the Camera2
scanner preview with the emulated camera and with the virtual scene camera, the frames reaching the decoder (logged on close), Cancel returns null (11, 16); the SMS
composer with the body (12); the dialer with the number (13); no map app on the emulator image: the Google Maps web page
opens in the browser (14); vibration and haptics report unsupported (the emulator has no vibrator) (15). Not verified:
a code read live from the camera (the virtual scene's poster cannot be brought into view without the emulator window),
e-mail (no mail app on the image: `IsComposeSupported` false, `ComposeAsync` false), real vibration.

iOS: verified in the iOS 26.5 simulator by the iOS workflow (runs 22-25, `samples/Gallery.iOS` `CommunicationSmoke.cs`):
the contact picker returns the picked contact (John Appleseed: name, two labelled phones, e-mail; idb taps the row by
position, the picker being a remote view), Face ID `NotEnrolled`, then enrolled and matched through the simulator's
BiometricKit notifications (`Succeeded`), the scanner is unsupported without a camera, the SMS composer opens and the app
comes back, Apple Maps opens a place (runs 22 and 23), e-mail and dialer report unsupported (no mail account or phone in
the simulator). Not verified: Vision decoding of a QR picture finds no code in the simulator, also on the CPU (to check
on a device); the camera scanner, the mail composer and real vibration (devices only). Opening another app is no longer
part of the scripted run: the gallery's timers stop in the background, so the run did not resume after Maps.

### Left (batch 2)

- Contacts: reading or writing the address book (`GetAll`, `CNContactStore`/`ContactsContract` with permission).
- Barcodes: a decoder shipped with WinForms-NT (or an optional ML Kit package for Google Play devices); torch and zoom
  controls in the scanner; a scanner view inside a form (`CameraView`).
- Biometrics: crypto-bound authentication (a Keystore/Keychain key unlocked by the prompt).
- E-mail on Android: whether the mail was sent is unknown (intents do not report it).
- Browser module (`Device.Browser`: Custom Tabs / `SFSafariViewController`) and the accessibility bridge (third group
  of the first list).

## Batch 3: motion sensors, flashlight, geocoding, app shortcuts, desktop location

The same modules, types and platform interfaces as WPF-NT's and MAUI-NT's `Device` (src/System.Windows.Forms/Devices/DeviceSensors.cs,
DeviceTypes.Sensors.cs; Platform/IPlatformDevice.Sensors.cs), with Essentials' members and units.

```csharp
Device.Accelerometer.ReadingChanged += (s, e) => label.Text = e.Reading.Acceleration.ToString();   // in g
Device.Accelerometer.ShakeDetected += (s, e) => Undo();
Device.Accelerometer.Start(SensorSpeed.UI);
Device.Compass.Start(SensorSpeed.UI, applyLowPassFilter: true);
Device.Flashlight.TurnOn();
IEnumerable<Location> places = await Device.Geocoding.GetLocationsAsync("Piazza del Colosseo, Roma");
Device.AppShortcuts.Set(new AppShortcut("new", "New order", icon: "plus"));
Device.AppShortcuts.Activated += (s, e) => OpenForm(e.ShortcutId);
```

| Module | Members | Android | iOS | Page (browser, remote) | Desktop |
|---|---|---|---|---|---|
| `Device.Accelerometer` (+ `ShakeDetected`), `Gyroscope`, `Magnetometer`, `Compass`, `Barometer`, `OrientationSensor` | `IsSupported`, `IsMonitoring`, `Start(SensorSpeed)`, `Stop()`, `ReadingChanged`, `LastReading`; `Compass.Start(speed, applyLowPassFilter)` | `SensorManager` (acceleration / standard gravity; the compass from the rotation matrix; the orientation quaternion from the rotation vector) | Core Motion (`CMMotionManager`, `CMAltimeter`: needs `NSMotionUsageDescription`); the compass from `CLLocationManager`'s heading | phones and tablets: accelerometer, gyroscope, compass, orientation from `devicemotion`/`deviceorientation`, polled every 200/100/50 ms; Safari grants motion access only after a tap | not supported |
| `Device.Flashlight` | `IsSupported`, `IsOn`, `TurnOn()`/`TurnOff()` (+ `Async`) | `CameraManager.SetTorchMode` (no permission) | the back camera's torch | not supported | not supported |
| `Device.Geocoding` | `IsSupported`, `Provider` (settable `IPlatformGeocoding`), `GetLocationsAsync(address)`, `GetPlacemarksAsync(lat, lon)` (+ synchronous) | `Geocoder` (none without Google Play: then `IsSupported` false) | `CLGeocoder` | an application `Provider` only | an application `Provider` only |
| `Device.AppShortcuts` | `IsSupported`, `Get()`, `Set(shortcuts)`, `Clear()` (+ `Async`), `Activated`, `LaunchId`; `AppShortcut(id, title, subtitle, icon)` | dynamic shortcuts (`ShortcutManager`, 7.1+; icon: a drawable by name; the activity's intent carries the id) | home screen quick actions (icon: an SF Symbol or an image by name); `WinFormsApplicationDelegate.PerformActionForShortcutItem` | not supported | not supported |
| `Device.Geolocation` on a desktop | as above | | | | Windows: the Windows location service (`Windows.Devices.Geolocation.Geolocator` through WinRT vtables, no SDK reference; "Let desktop apps access your location" must be on), listening by polling every second; macOS: Core Location polled on the main queue (an app bundle with `NSLocationWhenInUseUsageDescription`); X11, Wayland, SDL: not supported |

Readings reach the UI thread one at a time: a reading that arrives while the last one is still queued replaces it,
and nothing is raised after `Stop`. `ShakeDetected` uses Essentials' rule (three quarters of the samples of the last
half second above 13 m/s²); the compass filter is a circular mean of the last ten headings. A shortcut that launched
the application waits for the first `Activated` handler. Headless fakes (`HeadlessSensors.Report`,
`HeadlessFlashlight`, `HeadlessGeocoding.Places`, `HeadlessAppShortcuts.Activate`) and tests in
tests/System.Windows.Forms.Tests/DeviceSensorsTests.cs.

### Left (batch 3)

- Not run on a device yet: the Android and iOS sensors, torch, geocoder and shortcuts compile in CI only; Windows
  and macOS location are untested on real machines.
- Pinned shortcuts (Android `requestPinShortcut`), static shortcuts from resources, background location.

## Push notifications

`Device.PushNotifications` (`DevicePushNotifications`, `Devices/DevicePushNotifications.cs`): remote notifications sent
by the application's server through the push service of the platform.

```csharp
DevicePushNotifications push = Device.PushNotifications;
if (push.IsSupported)                                      // iOS: APNs; Android: when the app set a provider
{
    push.TokenChanged += (s, e) => server.SaveToken(e.Token);   // also after a refresh by the service
    push.MessageReceived += (s, e) => ShowOrder(e.Data["order"]); // in the foreground, and data-only messages
    push.NotificationTapped += (s, e) => OpenOrder(e.Data["order"]); // also the tap that launched the app (e.Launched)
    await push.RequestPermissionAsync();                   // alerts, sounds, badges (not needed for data messages)
    string? token = await push.RegisterAsync();            // null: push.LastError, RegistrationFailed
}
```

| Member | Behavior |
|---|---|
| `IsSupported`, `Service`, `Provider` | a push service is available (`APNs`, `FCM`...); `Provider` is the platform's unless the application sets its own `IPushNotificationProvider` |
| `RequestPermissionAsync()` | the notification permission (`Device.Permissions`, `PermissionType.Notifications`) |
| `RegisterAsync()` / `Register()` | registers and completes on the UI thread with the device token, or `null` when the registration failed (`LastError`, `RegistrationFailed`); `IsRegistered` |
| `Token`, `TokenChanged` | the last token, kept in the preferences (`winformsnt.push.token`): `TokenChanged` is raised when the token differs from the known one (first registration, refresh by the service), with `PreviousToken` |
| `MessageReceived` | a notification received while the app runs (in the foreground), or a data-only message; `PushNotificationMessage`: `Title`, `Body`, `Data` (custom keys), `MessageId`, `Payload` (JSON on iOS), `HasAlert` |
| `ShowInForeground` | a notification received in the foreground is also shown by the system (banner, list, sound); default `true` |
| `NotificationTapped` | a tap on a push notification, while running or to launch the app (`Launched`) |
| `UnregisterAsync()` / `Unregister()` | unregisters and forgets the token (tell the server too) |

Events are raised on the UI thread. `MessageReceived` and `NotificationTapped` raised before a handler is attached are
kept for the first handler (the tap that launched the app arrives before the main form exists). Providers report with
`PlatformDeviceEvents.RaisePushTokenChanged`, `RaisePushRegistrationFailed`, `RaisePushMessageReceived` and
`RaisePushNotificationTapped`, from any thread, also before the WinForms platform runs (delivered once it runs). Tests:
`HeadlessDevice.PushNotifications` (`HeadlessPushNotifications`: `RegisterHandler`, `RefreshToken`, `Fail`, `Receive`,
`Tap`), `tests/System.Windows.Forms.Tests/PushNotificationTests.cs`.

### iOS (APNs)

- `IOSPushNotifications`: `UIApplication.RegisterForRemoteNotifications()`; the answer comes to the application delegate:
  `WinFormsApplicationDelegate.RegisteredForRemoteNotifications` (the token: the device token bytes as lowercase
  hexadecimal, what APNs providers expect) and `FailedToRegisterForRemoteNotifications` (the error, for example "no valid
  aps-environment entitlement string found for application"); no answer in 60 s fails the registration. A token iOS
  gives later (renewal) raises `TokenChanged`. An application delegate that overrides these methods calls the base.
- Notifications go through the notification center delegate of the local notifications (installed while the app
  finishes launching, so the tap that launched the app is delivered): a notification with a `UNPushNotificationTrigger`
  (or an `aps` payload) is a push: `willPresentNotification` raises `MessageReceived` (banner when
  `ShowInForeground`), `didReceiveNotificationResponse` raises `NotificationTapped` (`Launched` when the launch options
  had a remote notification). The message: the `aps.alert` title and body (or the alert string), the keys outside
  `aps` as `Data` (strings as they are, dictionaries and arrays as JSON), `gcm.message_id` as `MessageId` (Firebase
  over APNs), the whole user info as JSON in `Payload`.
- Data-only pushes (`"content-available": 1`) come to `application:didReceiveRemoteNotification:fetchCompletionHandler:`
  (`WinFormsApplicationDelegate.DidReceiveRemoteNotification`), also in the background: `MessageReceived`, then the
  completion handler 3 s later (the handlers run from the WinForms queue). A push with an alert while the app is active
  is reported once (by the notification center delegate).
- **App setup:**
  - Entitlement `aps-environment` (`development` for debug builds, `production` for App Store and TestFlight builds),
    in an entitlements file (`CodesignEntitlements`). On a device it must be granted by the provisioning profile: an
    App ID with the Push Notifications capability (Apple developer account, Certificates, Identifiers & Profiles) and a
    profile made after enabling it. The gallery sets `samples/Gallery.iOS/Push.Entitlements.plist` for simulator
    builds only (the unsigned device builds of CI have no profile to sign it), with an ad hoc signature
    (`CodesignKey` `-`: a build with entitlements must be signed, and CI has no certificate). An app's own entitlements
    file replaces the SDK's default one, so it also lists `application-identifier` and `keychain-access-groups`
    (`$(AppIdentifierPrefix)$(CFBundleIdentifier)`): without them the Keychain refuses `Device.SecureStorage`
    (`errSecMissingEntitlement`).
  - Info.plist: `UIBackgroundModes` with `remote-notification` for data-only pushes (not needed for alerts).
  - The server sends to APNs (HTTP/2, `api.sandbox.push.apple.com` for development tokens, `api.push.apple.com` for
    production) with an APNs authentication key (`.p8`, its key ID and the team ID, from the developer account) or a
    certificate, the `apns-topic` header set to the bundle identifier.
- **Simulator:** the simulator can register with APNs on Apple silicon Macs (macOS 13+) and receives pushes from
  `xcrun simctl push <device> <bundle id> payload.apns` (no server, no key), which `tools/ios/smoke.sh` uses: the
  gallery's smoke run (`PushSmoke`) registers (a token or the error is logged: it depends on the host), sends a push
  in the foreground (`MessageReceived` with its data, checked), one while the app is in the background whose banner is
  tapped (`NotificationTapped`, checked; when no tool can tap the banner, the notification center delegate is called
  with a response to the delivered notification, and the log says so) and a data-only push (logged). Results in CI
  (iOS 26.5 simulator, iPhone and iPad, runs 44 and 45; the whole smoke run passed in run 45): the foreground push raised `MessageReceived` with its title, body and
  data (a string and a JSON object); the background push was delivered (banner screenshot) and, idb not finding the
  banner, its tap went through the delegate path and raised `NotificationTapped` with its data; the registration got
  no answer from APNs within 20 s on the CI runner; the data-only push did not reach
  `application:didReceiveRemoteNotification:fetchCompletionHandler:` (whether `simctl push` delivers silent pushes to
  a foreground app is to be checked).
- **Needs a real device and an APNs key:** delivery through Apple's servers (the token sent to a server that calls
  APNs), production tokens, the tap that cold-launches the app from a push, data-only pushes waking a suspended app
  (iOS throttles them), token renewal.

### Android (Firebase Cloud Messaging, pluggable)

WinForms-NT ships no push service on Android: FCM needs the Google Play services client libraries
(`Xamarin.Firebase.Messaging`, several MB with their dependencies), the app's `google-services.json` and a Google
Play device, which the package should not impose on every app. So `Device.PushNotifications.IsSupported` is `false` on
Android until the application sets a provider:

1. Add `Xamarin.Firebase.Messaging` and `google-services.json` (`<GoogleServicesJson Include="google-services.json" />`)
   to the Android app, and `POST_NOTIFICATIONS` to its manifest (Android 13+).
2. A provider over the Firebase token API, set before the main form uses push notifications (for example in
   `WinFormsActivity.OnCreate` before `base.OnCreate`):

   ```csharp
   sealed class FcmProvider : IPushNotificationProvider
   {
       public string Name => "FCM";

       public async Task<string> RegisterAsync()
           => (await FirebaseMessaging.Instance.GetToken().AsAsync<Java.Lang.String>()).ToString();

       public Task UnregisterAsync() => FirebaseMessaging.Instance.DeleteToken().AsAsync();
   }

   Device.PushNotifications.Provider = new FcmProvider();
   ```
3. A messaging service that forwards to WinForms-NT (`AndroidPushNotifications`):

   ```csharp
   [Service(Exported = false)]
   [IntentFilter(["com.google.firebase.MESSAGING_EVENT"])]
   public sealed class PushService : FirebaseMessagingService
   {
       public override void OnNewToken(string token) => AndroidPushNotifications.OnNewToken(token);

       public override void OnMessageReceived(RemoteMessage message)
           => AndroidPushNotifications.OnMessageReceived(message.GetNotification()?.Title, message.GetNotification()?.Body, message.Data, message.MessageId);
   }
   ```

   FCM calls `OnMessageReceived` for data messages, and for notification messages while the app is in the foreground
   (FCM does not show those: show a local notification with `Device.LocalNotification` if wanted). While the app is in
   the background FCM shows notification messages itself; their tap opens the launcher activity with the message data
   as extras, which `WinFormsActivity` recognizes (`google.message_id`) and raises `NotificationTapped` with the data
   (FCM's `google.*`, `gcm.*`, `from` and `collapse_key` extras left out), with no provider code; `Launched` when the tap
   started the activity.

Another service (a self-hosted one, UnifiedPush) plugs in the same way. Not run on Android (no Firebase project in CI):
`AndroidPushNotifications` and the launcher intent of a tap are compile-checked; the core path they call is unit-tested.

## Debug builds

**What a Debug build runs.** .NET for Android (Mono, the default runtime of `net10.0-android`) sets
`UseInterpreter=true` by default in Debug (`Microsoft.Android.Sdk.DefaultProperties.targets`: "User-facing
configuration-specific defaults"), because C# Hot Reload on Mono needs the interpreter. Visual Studio does not have to
pass anything: a plain Debug build or deployment already gets `AndroidAotMode=Interpreter`, and every method of the app,
WinForms-NT, System.Drawing.Managed and the framework is interpreted (checked with `dotnet msbuild -getProperty` on
Gallery.Android: `UseInterpreter=true`, `AndroidAotMode=Interpreter`, `RunAOTCompilation=false`, `Optimize=false`).
Release builds of the samples compile everything ahead of time with LLVM. SDM rasterizes every pixel in managed code,
so the interpreter made a Debug app several times slower than Release: on a phone a tap took seconds.

iOS is different (read from the `Microsoft.iOS.Sdk` 26.5 targets, not run: no ios workload on Linux): the interpreter is
only on when the project sets `UseInterpreter=true`/`MtouchInterpreter`; Debug runs the JIT in the simulator and AOT
code on a device, and Hot Reload stops with "Can't use Hot Reload ... unless the interpreter is enabled".

**The defaults now.**

- The Android samples set `UseInterpreter=false` in Debug (when it is not set already): the JIT. Breakpoints, stepping,
  watches and exceptions work as before; C# Hot Reload does not (it needs the interpreter).
- The package does the same for applications: `buildTransitive/IceTeaGroup.WinForms-NT.props` (imported before the project file and
  before the SDK defaults) sets `UseInterpreter=false` unless `UseInterpreter` or `AndroidUseInterpreter` is already
  set. On iOS and the desktop, false is already the default: nothing changes there.
- The WinForms-NT libraries compile optimized in Debug when they are built for a mobile app (Directory.Build.targets):
  the Android and iOS backends always, the core library (net10.0, shared with the desktop) when built through
  `WinFormsNT.Mobile.slnx` or with `-p:WinFormsNTOptimizeLibraries=true`. `DEBUG` and the symbols stay: breakpoints in
  WinForms-NT still bind, with some locals optimized away. The package ships Release assemblies anyway.
- Upstream's DEBUG tracking of the pen and brush cache scopes (a class with a finalizer and a `StackTrace` per pen or
  brush taken while painting) is opt-in (`TRACK_CACHE_SCOPES`); no measurable effect on the timings below, but it was
  per-frame work of Debug builds only.

**Opting out (Hot Reload).** Set the interpreter in the application project, for Debug only:

```xml
<PropertyGroup Condition="'$(Configuration)' == 'Debug'">
  <UseInterpreter>true</UseInterpreter>
</PropertyGroup>
```

(or build with `-p:UseInterpreter=true`; `WinFormsNTKeepInterpreter=true` leaves the SDK default alone).
`-p:WinFormsNTDebugLibraries=true` builds the WinForms-NT libraries unoptimized, for debugging WinForms-NT itself.

**Measured** (Gallery.Android, android-x64, API 28 emulator in software emulation without KVM: absolute times are
several times those of a phone, the ratios are what matter). "Repaint" is `Form.Refresh()` of the main form (mean of 5,
three rounds); "panel tap" is the time from the finger lifting to the last screen update of a tap on a panel (the status
label changes; the first tap after start, slower in every build, left out); "Say hello" is the same for the button that opens a MessageBox (the first time, then warm).

| Build | Repaint | Panel tap | Say hello: first / warm |
|---|---|---|---|
| Debug, interpreter (the SDK default before this change) | 1290–1780 ms | 650–1580 ms | 7.3 s / 4.0–5.6 s |
| Debug, JIT, unoptimized WinForms-NT | 270–420 ms | 230–380 ms | 4.9 s / 1.1–1.8 s |
| Debug, JIT, optimized WinForms-NT (`WinFormsNT.Mobile.slnx`, `WinFormsNTOptimizeLibraries`) | 250–260 ms | 190–280 ms | 4.1 s / 1.0–1.1 s |
| Debug, JIT, everything optimized, no debug symbols (`-p:Optimize=true`, for comparison) | 195–200 ms | 200–310 ms | 3.3 s / 0.8–1.3 s |
| Release (AOT with LLVM) | 150–190 ms | 155–185 ms | 1.9 s / 0.7–0.9 s |

The interpreter was about 9 times slower than Release; a Debug build with the JIT is within about 1.6 times of it.
Startup (to the first frame) did not change much (`am start` 11–12 s in Debug either way, 9 s in Release), most of it
loading the assemblies of a Debug APK.

## Suggested first batch

1. `Device.Permissions`, `Device.Launcher` (exists as `OpenUri`), `Device.Share`, `Device.Media` (pick/capture photo),
   native `OpenFileDialog`/`SaveFileDialog`/`FolderBrowserDialog` on mobile, native `DateTimePicker` sheet.
2. Keyboard types/return key/autofill, safe areas + status bar, `Device.SecureStorage`, `Device.FileSystem`,
   `Device.Geolocation`, `Device.LocalNotification`, deep links.
3. `Device.Contacts` (picker), `Device.Authentication` (biometrics), barcode scanner, email/SMS/maps/browser,
   accessibility bridge.

Items 1 and 2 are implemented on Android and iOS (see "Batch 1" and "Batch 1 on iOS" above). Item 3 is implemented except the browser module and the accessibility bridge (see "Batch 2").
