# The Northwind dashboard on every platform

The same three states of `samples/NorthwindDashboard` — the Overview, the Orders grid, and the details dialog of order
#11077 open over the Orders grid — in the light and in the dark theme, on every platform WinForms-NT runs on. The data
is the embedded Northwind database (the dashboard's "today" is the last order date, May 6, 1998), so every platform
shows the same numbers; the dialog is always the one of the most recent order, selected in the grid behind it.

Files: `docs/images/northwind/<platform>-<light|dark>-<overview|orders|dialog>.png`.

| Platform | Light: Overview | Light: Orders | Light: order dialog | Dark: Overview | Dark: Orders | Dark: order dialog |
|---|---|---|---|---|---|---|
| Browser (WebAssembly, Chromium) | ![](images/northwind/browser-light-overview.png) | ![](images/northwind/browser-light-orders.png) | ![](images/northwind/browser-light-dialog.png) | ![](images/northwind/browser-dark-overview.png) | ![](images/northwind/browser-dark-orders.png) | ![](images/northwind/browser-dark-dialog.png) |
| Linux (X11) | ![](images/northwind/linux-light-overview.png) | ![](images/northwind/linux-light-orders.png) | ![](images/northwind/linux-light-dialog.png) | ![](images/northwind/linux-dark-overview.png) | ![](images/northwind/linux-dark-orders.png) | ![](images/northwind/linux-dark-dialog.png) |
| Windows (Win32) | ![](images/northwind/windows-light-overview.png) | ![](images/northwind/windows-light-orders.png) | ![](images/northwind/windows-light-dialog.png) | ![](images/northwind/windows-dark-overview.png) | ![](images/northwind/windows-dark-orders.png) | ![](images/northwind/windows-dark-dialog.png) |
| macOS (AppKit) | ![](images/northwind/macos-light-overview.png) | ![](images/northwind/macos-light-orders.png) | ![](images/northwind/macos-light-dialog.png) | ![](images/northwind/macos-dark-overview.png) | ![](images/northwind/macos-dark-orders.png) | ![](images/northwind/macos-dark-dialog.png) |
| iPad (simulator) | ![](images/northwind/ipad-light-overview.png) | ![](images/northwind/ipad-light-orders.png) | ![](images/northwind/ipad-light-dialog.png) | ![](images/northwind/ipad-dark-overview.png) | ![](images/northwind/ipad-dark-orders.png) | ![](images/northwind/ipad-dark-dialog.png) |
| iPhone (simulator) | ![](images/northwind/iphone-light-overview.png) | ![](images/northwind/iphone-light-orders.png) | ![](images/northwind/iphone-light-dialog.png) | ![](images/northwind/iphone-dark-overview.png) | ![](images/northwind/iphone-dark-orders.png) | ![](images/northwind/iphone-dark-dialog.png) |
| Android phone (emulator) | ![](images/northwind/android-light-overview.png) | ![](images/northwind/android-light-orders.png) | ![](images/northwind/android-light-dialog.png) | ![](images/northwind/android-dark-overview.png) | ![](images/northwind/android-dark-orders.png) | ![](images/northwind/android-dark-dialog.png) |
| Android tablet (emulator) | ![](images/northwind/android-tablet-light-overview.png) | ![](images/northwind/android-tablet-light-orders.png) | ![](images/northwind/android-tablet-light-dialog.png) | ![](images/northwind/android-tablet-dark-overview.png) | ![](images/northwind/android-tablet-dark-orders.png) | ![](images/northwind/android-tablet-dark-dialog.png) |

After a run of the Screenshots workflow, copy the PNGs of its `northwind-shots` artifact into
`docs/images/northwind/` and replace the cells of that platform with the pictures
(`![](images/northwind/macos-light-overview.png)` and so on). Check the logs of the artifact first
(`<platform>-shots.log`, `iphone.log`, `ipad.log`): a desktop set is 1440x900 and its log has no line with "FAILED";
a file named `<prefix>-FAILED-...png` is the screen of a simulator whose app did not show the state, not a result.

The Windows set is the one of the first run of the workflow (windows-latest, a 1920x1080 desktop). The macOS, iPad and
iPhone sets are the ones of the second run (44859902965): macOS 1440x900, composed from the windows' own drawing because
the display of the runner is smaller than the page; iPad 1668x2420 (client 834x1158, the Tablet profile); iPhone
1206x2622 (client 402x778, the Phone profile). The sets of the first run for these three were not usable: see "The
first run" below.

## How each set is taken

| Platform | Command | Window and size | Captured with |
|---|---|---|---|
| Browser | `tools/shots/browser.sh <out>` | Headless Chromium (Playwright), a 1440x900 page at device pixel ratio 1; interpreter publish of `samples/NorthwindDashboard.Browser`; the page's query options `?view=`, `?theme=`, `?dialog`, `?still` | Playwright's page screenshot |
| Linux | `tools/shots/desktop.sh <out>` | The X11 backend (`WINFORMS_NT_PLATFORM=x11`), a real window with a 1440x900 client area at scale 1; under Xvfb (1920x1200, 96 dpi, no window manager) when there is no `DISPLAY` | The X server: `XGetImage` of the root window over the page's client area (`X11Platform.CaptureScreen`) |
| Windows | `tools/shots/desktop.sh <out>` (bash of Git for Windows) | The Win32 backend, a real window with a 1440x900 client area on the desktop | The screen: `BitBlt` over the page's client area (`Win32Platform.CaptureScreen`) |
| macOS | `tools/shots/desktop.sh <out>` | The AppKit backend, a real window with a 1440x900 client area, also on a display smaller than it (`WINFORMS_NT_UNCONSTRAINED=1`, set by `--shots` on macOS) | The screen, `screencapture -x -R` over the page's client area, when the page is whole on the display; else the windows' own drawing, composed as on the screen (see below) |
| iPhone, iPad | `tools/shots/ios.sh <udid> <app> <out> <iphone\|ipad>` | The simulator's screen (portrait, as booted); one launch per state with the arguments `--view`, `--dialog`, `--theme` | `xcrun simctl io <udid> screenshot`, after the app reported the state |
| Android | `tools/shots/android.sh <apk> <out> [prefix]` | The device's screen (the emulators `t28`: 1080x1920 at 420 dpi, a phone; `tab28`: 2560x1600 at 240 dpi, a tablet); deep links `winformsnt://northwind/<view>?theme=<light\|dark>[&dialog=1]` | `adb exec-out screencap -p` |

The desktop set is one option of the sample, the same on the three desktop platforms:

```
NorthwindDashboard --shots <dir> [--theme dark] [--size WxH]
```

It moves the pointer of the system to the edge of the screen (nothing is drawn hot, no tooltip opens), turns the
animations off (`AnimationSettings.ReduceMotion`), shows the page with a 1440x900 client area, then for each state
shows it (`ShotState`, `MainPage.ShowState`), waits 1.5 s and reads the page's client area back from the screen, the
order dialog included, as `<dir>/<linux|windows|macos>-<light|dark>-<overview|orders|dialog>.png`. It exits with 0 when
the three pictures were written and the page had the size asked (else 2: a desktop that limits the window gives
pictures of another size and another profile, and a line "SHOTS: FAILED").

When the screen cannot be read, or the page is not whole on it, the pictures are composed from the windows' own drawing
instead (`Control.DrawToBitmap`): the client area of the page, and over it the order dialog with its frame, at the
place it has over the page on the screen. The log (`<platform>-shots.log`, written by `desktop.sh`) says which: one line
"SHOTS: capture: the screen ..." or "SHOTS: capture: the windows' own drawing ..." per theme, and the source of each
picture ("screen: X11 XGetImage of the root window", "screen: Win32 BitBlt", "screen: screencapture -R", or "the windows'
own drawing (DrawToBitmap), not the screen"). The two give the same picture where both can be taken: on X11 the pictures
composed with a 1024x768 Xvfb (`WINFORMS_NT_UNCONSTRAINED=1`) are identical, pixel for pixel, to the ones read from a
1920x1200 screen. What the composed pictures do not have is what only the system draws: the shadow of the dialog on
macOS.

**A page larger than the display (macOS).** A form is normally no larger than the desktop
(`SystemInformation.MaxWindowTrackSize`, enforced by `Form.SetBoundsCore` as on Windows): on the 1024x768 display of a
CI Mac the 1440x900 page became 1020x741, the Tablet profile. With the environment variable
`WINFORMS_NT_UNCONSTRAINED=1` that limit is off, and the AppKit backend also answers `constrainFrameRect:toScreen:`
with the frame asked (AppKit moves and shrinks titled windows to fit the screen; the backend's windows are borderless,
which it leaves alone, so this is a safeguard). `NorthwindDashboard --shots` sets the variable for itself on macOS,
before the backend starts; nothing else does. The page then lays out at 1440x900 (the Default profile), partly outside
the display, and the pictures are the composed ones. `tools/shots/macos-display.swift [min-width min-height]` lists the
modes of the main display and switches to the smallest one at scale 1 that is at least 1600x1000 (public CoreGraphics
API, for the login session), when the display has one: then the page is whole on the screen and is read from it. The
workflow runs it first and goes on whatever it finds.

On the phones and tablets the same states are reached from outside: the Android activity handles the links
`winformsnt://northwind/overview|orders?theme=light|dark&dialog=1` at launch and while it runs
(`adb shell am start -a android.intent.action.VIEW -d "<link>" org.winformsnt.northwind`), the iOS app takes the launch
arguments of the desktop (`xcrun simctl launch <udid> org.winformsnt.northwind --view orders --dialog --theme dark`; it
has no link of its own, since the `winformsnt` scheme belongs to the gallery on iOS). Each state shown is reported with
a line `NORTHWIND-STATE <state> <theme> client <w>x<h> … profile <Phone|Tablet|Default> font <family> platform <name>`
(Android: logcat tag `Northwind`; iOS: the console and `Documents/northwind-state.log`; desktop and browser: the
console); the scripts wait for it, then for two identical screenshots in a row.

`tools/shots/ios.sh` launches the app the way the smoke of `ios.yml` does (`tools/ios/smoke.sh`): uninstall, install,
then for each state `xcrun simctl launch --console --terminate-running-process <udid> org.winformsnt.northwind
<arguments>` in the background, its output (the app's console) in a file. A launch that fails, an app that exits or a
state that is not reported in 75 s is tried again after 5 s, the third time with a plain `xcrun simctl launch` (the line
then comes from `Documents/northwind-state.log`). When a state still is not shown, the script saves the screen as
`<prefix>-FAILED-<theme>-<state>.png`, prints the app's console, the system log of the simulator about the app
(`xcrun simctl spawn <udid> log show --last 3m`, SpringBoard and the app) and the newest crash report
(`~/Library/Logs/DiagnosticReports`), in the job log and in `<prefix>.log`, and stops: the other states would fail the
same way (about 5 minutes for a device that cannot launch the app, instead of 10). A picture is saved only for a state
the app reported, so the home screen is never a result.

## The Screenshots workflow

`.github/workflows/screenshots.yml` (Actions > Screenshots > Run workflow, on the branch to take the pictures of; it
never runs by itself) produces the sets that need other machines and uploads them as one artifact, `northwind-shots`.
Each platform is an input (a check box); nothing is tested and each job builds only the sample it runs.

| Job | Runner | What it does | Minutes (about) |
|---|---|---|---:|
| `windows` | windows-latest | Sets the desktop to 1920x1080, `tools/shots/desktop.sh` | 4 |
| `macos` | macos-latest | Lists the display modes and switches to a larger one if there is one (`tools/shots/macos-display.swift`), `tools/shots/desktop.sh` | 4 |
| `ios` | macos-latest | Xcode 26.5, the ios workload (pinned as in `ios.yml`), builds `samples/NorthwindDashboard.iOS` for the simulator as `ios.yml` does, boots an iPhone and an iPad, `tools/shots/ios.sh` on each (12 minutes at most per device) | 15 |
| `linux` | ubuntu-latest | Xvfb, `tools/shots/desktop.sh`; with the `browser` input also the wasm-tools workload, Playwright and `tools/shots/browser.sh` | 3 (8 with the browser) |
| `android` (off by default) | ubuntu-latest | The android workload, builds `samples/NorthwindDashboard.Android` for x64, a Pixel 6 emulator (API 34, KVM), `tools/shots/android.sh` | 15 |
| `collect` | ubuntu-latest | Merges the jobs' artifacts into `northwind-shots` (pictures and logs; it succeeds also when jobs were skipped or failed) | 1 |

With the defaults (windows, macos, ios, linux) a run is about 27 runner minutes: 4 on Windows, 19 on macOS, 4 on Linux.
On a private repository macOS minutes count 10 times and Windows minutes twice. The workflow file on the default branch
is the one GitHub offers to run (and it must exist there for "Run workflow" to appear); the scripts and the sample are
those of the branch chosen in the dialog. Keep `.github/workflows/screenshots.yml` the same on both.

### The first run

Run 44855287855 (the four default jobs):

- **Windows**: six 1440x900 pictures of the 1920x1080 desktop, the ones in the table above.
- **macOS**: the display of the runner is 1024x768, so the page was limited to a 1020x741 client area (the Tablet
  profile) and, not being whole on the screen, drawn by the windows themselves. Since then the page keeps its 1440x900
  on macOS and the run fails when it does not (see "A page larger than the display").
- **iPhone, iPad**: every `xcrun simctl launch` ended at once with "Simulator device failed to launch
  org.winformsnt.northwind. The request was denied by service delegate (SBMainWorkspace)"
  (`FBSOpenApplicationServiceErrorDomain`, code 1), on both devices, and the pictures were the home screen (with the
  Northwind icon: the install had worked). The script launched with `--stdout=shots/iphone-console.txt
  --stderr=shots/iphone-stderr.txt`, paths relative to the folder of the job. That is the most likely cause, and the
  only difference from a launch that works: the files are opened on the simulator's side, where a path that is not
  absolute does not name the file meant, and a launch whose output cannot be opened is denied with this message. The
  smoke of `ios.yml` launches the same bundle, built the same way, in the same simulators with `--console` and no
  file, and it starts. The script now launches as the smoke does. The denial came in a second or two with no crash
  report, where a crash of the app at startup still gives a launch that succeeds, so the launch arguments and the
  embedded fonts are unlikely to be what failed; this could not be tried without a Mac. Should a launch fail again,
  the log now shows SpringBoard's reason and the app's console.
- The three desktop jobs all wrote `shots.log`, and the merged artifact kept one of them: the logs are now
  `windows-shots.log`, `macos-shots.log` and `linux-shots.log`.

## Fonts

The dashboard draws with Inter, the font of the live application. Its three static files (Regular, SemiBold, Bold;
Inter 4.1, SIL Open Font License 1.1, see THIRD-PARTY-NOTICES.md) live in `samples/NorthwindDashboard.Browser/fonts`:
the browser build serves them with the page, and the desktop, Android and iOS builds embed them
(`NorthwindDashboard.Fonts.*.ttf`) and register them at startup (`Nw`, `FontRegistry.AddMemoryFont`), so the shell,
the cards and the grids use the same font everywhere without anything installed (`NORTHWIND_SYSTEM_FONTS=1` skips the
embedded files: the installed Inter, or Segoe UI and its fallbacks). The `NORTHWIND-STATE` line names the family in
use.

Not Inter, and different from platform to platform:

- The parts the library paints with the UI font (`Control.DefaultFont`: chart axes and legends, KPI values, the
  timeline, title bars drawn by the backend): Segoe UI on Windows, the built-in Selawik where Segoe UI is missing.
- The KPI captions ("REVENUE", "ORDERS"…) use the first monospace family the system has (Consolas, Cascadia Mono,
  DejaVu Sans Mono, Liberation Mono, Menlo, Courier New): DejaVu Sans Mono in the Linux set; the browser and the
  Android emulator have none of them and fall back to a proportional font.

## Differences between platforms

- **Size.** The browser and the three desktops are 1440x900 pictures of the page's client area at scale 1 (the Default
  profile: sidebar, four KPI cards in a row). A desktop with a display scale above 100 % gives a larger picture of the
  same layout. Phones and tablets are their own screens: the Phone profile (one column, the sidebar behind the menu
  button, the order dialog covering the page) below 768 units of width, the Tablet profile (icon rail) below 1200.
  The Android phone here is 411x683 units (Phone); the Android tablet, 2560x1600 at 240 dpi in landscape, is 1706x1010
  units, wider than the desktop pictures, so it shows the Default profile.
- **Window frame.** The pictures of the desktops show the client area only, so the frame of the page (native on
  Windows and macOS; drawn by the backend under Xvfb, where there is no window manager) is not in them. The order
  dialog is a window of its own over the page: its title bar is the platform's (drawn by the backend in the browser,
  under Xvfb and on the phones).
- **The dialog is not modal in the scripted states** (so that the script keeps running), except in the browser, where
  `?dialog` shows it with `ShowDialog` through JSPI. It is centered on the page's client area in both cases.
- **The dialog on Android** covers the whole screen, on the tablet too: an owned window always fills the screen there
  (`OrderDialog.FitProfile`), so the Orders grid and the selected order are not visible behind it.
- **System bars.** The Android pictures include the navigation bar of the emulator, the iOS pictures the status bar
  (its clock set to 9:41) and the home indicator.
- **Text rendering** is the managed engine's on every platform, from the same font files. The browser and the X11
  pictures still differ in the placement of some glyphs by a fraction of a pixel (about 1 to 3 % of the pixels of a
  picture differ by more than 8 %, all of them on text edges); on Windows the text smoothing follows the system's
  setting.
