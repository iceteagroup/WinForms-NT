# Native UI switches

Some features can use the platform's own user interface (the Android and iOS pickers, the browser's file chooser) or
WinForms-NT's, drawn by WinForms. The `NativeUI` class (`System.Windows.Forms`) holds one switch per feature. WinForms-NT,
MAUI NT and WPF NT have the same switches, with the prefix `WinFormsNt`, `MauiNt` or `WpfNt`.

Each switch is read the first time it is used, from:

1. the `NativeUI` property, set in code before the feature is used;
2. else the AppContext switch `WinFormsNt.<Feature>` (a `RuntimeHostConfigurationOption` in the project);
3. else the environment variable `WINFORMSNT_<FEATURE>`;
4. else the default.

Values are not case sensitive; an unknown value is the default.

| Property | AppContext switch | Environment variable | Values (default first) | What it does in WinForms-NT |
| --- | --- | --- | --- | --- |
| `Dialogs` | `WinFormsNt.Dialogs` | `WINFORMSNT_DIALOGS` | `Native`, `Nt` | `OpenFileDialog`, `SaveFileDialog`, `FolderBrowserDialog`: the system's own dialog. Windows: the Open and Save dialogs of Windows and its folder picker; macOS: `NSOpenPanel` and `NSSavePanel`; Linux (X11, Wayland, SDL): the desktop's file chooser through the XDG desktop portal (no portal: WinForms-NT's dialog); Android and iOS: the system document picker; browser and remote backends: the browser's file chooser. `MessageBox`: the system's message box on Windows (user32's `MessageBox`), macOS (`NSAlert`), Android (`AlertDialog`) and iOS (`UIAlertController`), not with a Help button; elsewhere WinForms-NT's. `Nt`: WinForms-NT's dialogs and message boxes everywhere. `CommonDialog.UseNativeDialog = false` turns it off for one dialog; while an MCP agent drives the application WinForms-NT's are shown |
| `DateTimePicker` | `WinFormsNt.DateTimePicker` | `WINFORMSNT_DATETIMEPICKER` | `Native`, `Nt` | The drop-down of `DateTimePicker`: the system date and time pickers on Android and iOS, and the browser's own picker in a phone or tablet browser (WebAssembly, remote); desktops and desktop browsers always show the month calendar, and so does a browser that refuses to open its picker. `DateTimePicker.NativePicker = false` turns it off for one picker |
| `TextSelection` | `WinFormsNt.TextSelection` | `WINFORMSNT_TEXTSELECTION` | `Native`, `Nt` | Android and iOS: a long press in a text box shows selection handles, dragged with the finger, and the system's edit menu. Android: the word is selected and Android's floating toolbar (Cut, Copy, Paste, Select all) shows; iOS: the selection made by the press and drag, with UIKit's edit menu (Cut, Copy, Paste, Select, Select All). Phone and tablet browsers (WebAssembly, remote): an invisible text field lies over the focused text box (not a password box), so the browser's own long press, selection handles and edit menu work; its edits and selection go to the box. `Nt`: no handles and no system menu; a long press shows WinForms-NT's edit menu (Undo, Cut, Copy, Paste, Delete, Select All) |
| `WebView` | `WinFormsNt.WebView` | `WINFORMSNT_WEBVIEW` | `Native`, `None` | The engine of the web views (`WebBrowser`, WebView2). `Native`: the platform's (WebView2 on Windows, WKWebView on macOS and iOS, Android's WebView, an iframe in WebAssembly and remote; on Linux WebKitGTK). `None`: no web views. A name a platform does not have gives its own engine |
| `WebViewSandbox` | `WinFormsNt.WebViewSandbox` | `WINFORMSNT_WEBVIEWSANDBOX` | `false`, `true` | Whether WebKitGTK (Linux) runs web pages in its sandbox ([WEBBROWSER.md](WEBBROWSER.md), "WebKit's sandbox"). Set it before the first web view. The system web views of Windows, macOS, iOS and Android always have their own sandbox |
| `RemoteFiles` | `WinFormsNt.RemoteFiles` | `WINFORMSNT_REMOTEFILES` | `Client`, `Server` | Remote backend: `Client` uploads from and downloads to the user's device; `Server` shows WinForms-NT's dialogs over the server's file system, for trusted users of an internal tool ([REMOTE.md](REMOTE.md)) |
| `McpNativeDialogs` | `WinFormsNt.Mcp.NativeDialogs` | `WINFORMSNT_MCP_NATIVEDIALOGS` | `false`, `true` | While an MCP agent drives the application the file dialogs are WinForms-NT's, which an agent can work; `true` keeps the platform's ([MCP.md](MCP.md)) |

In a project file:

```xml
<ItemGroup>
  <RuntimeHostConfigurationOption Include="WinFormsNt.DateTimePicker" Value="Nt" />
  <RuntimeHostConfigurationOption Include="WinFormsNt.RemoteFiles" Value="Server" />
</ItemGroup>
```

In code, before the first form:

```csharp
NativeUI.Dialogs = NativeUIMode.Nt;
```
