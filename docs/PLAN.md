# Plan for the remaining features

Everything still open besides ActiveX (left out), see docs/STATUS.md. Each workstream is developed on its own `claude/*` branch, pushed after every milestone (commits
with `[skip ci]` while CI is paused) and merged into `main` after review. Workstreams touching the same files run one
after the other.

| # | Workstream | Branch | Depends on | State |
|---|---|---|---|---|
| W1 | WebView2-compatible control (Microsoft.Web.WebView2 WinForms API on every engine) | `claude/webview2` | — | merged into main |
| W2 | Core controls batch: form system menu, MDI keyboard move/size, ListView free positioning (AutoArrange off), ListBox CustomTabOffsets, drop-down opacity, ToolTip forwarding in UpDownBase and SplitContainer, IME composition completion (platform API) and Korean one-character completion, locale change refresh (SystemEvents.UserPreferenceChanged), AutoComplete history/recent lists (WinForms-NT kept lists) | `claude/controls-batch` | — | merged into main |
| W3 | Linux desktop (SDL3 backend): drag and drop with other applications in both directions with DragEnter/DragOver feedback (X11 XDND, Wayland data device), all formats; clipboard images (and HTML, RTF, files) through SDL clipboard MIME data | `claude/linux-dnd-clipboard` | — | merged into main (done on X11 (verified under Xvfb with xclip and GTK 3, tests/X11Interop/run.sh); Wayland: clipboard and drops of files/text through SDL (not run), no native drag source or drop feedback (needs a second wl_data_device beside SDL's)) |
| W4 | Mobile drag and drop: Android (`View.startDragAndDrop`, `OnDragListener`, split screen and DeX), iOS/iPadOS (`UIDragInteraction`, `UIDropInteraction`) | `claude/mobile-dnd` | W3 merged (shared core drag code) | merged into main |
| W5 | WebBrowser (and WebView2) on Android (`android.webkit.WebView`), iOS (`WKWebView`) and Linux Wayland; Linux POST bodies and extra headers | `claude/webview-mobile-wayland` | W1 merged (shared hosting code) | merged into main: Android verified on the API 28 emulator; Linux Wayland as WPE WebKit offscreen, verified with WPE 2.48 (Debian 13 chroot, SDL offscreen driver); POST/headers verified on WebKitGTK and WPE; iOS written, not compiled here (no ios workload), checked by the iOS CI job's gallery smoke run |
| W6 | RichTextBox: right-to-left visual caret and selection, table editing (insert/delete rows and columns, resize) and RichEdit table marks in `Text`, hidden text, styles, headers/footers kept through RTF, exact/at-least line spacing, localizable toolbar captions, native text input on iOS for RichTextBox | `claude/richtextbox-2` | — | merged into main (done on the branch (iOS part compile-checked by inspection only: no ios workload)) |
| W7 | Rendering on the theme engine: ControlPaint, NTClassic (DrawEdge/DrawFrameControl) and the ToolStrip renderers; `VisualStylesMode.Net11` modern look for TextBox, ComboBox, UpDown and GroupBox (from the upstream .NET 11 sources) | `claude/theme-rendering` | W2 merged (same control files) | merged into main |
| W9 | Localization: every hard-coded UI string (MessageBox/TaskDialog buttons, the managed file/folder/font/color/print dialogs, ThreadExceptionDialog, MDI window list, editors, RichTextBox toolbar, modern controls, mobile pickers and sheets) into SR.resx with a pseudo-localization test; the upstream translations of the WinForms strings (13 languages, dotnet/winforms xlf files) as satellite assemblies; WinForms-NT's own strings translated into the same languages (machine translated, flagged for review; Wisej.NET translations reused); the UI culture from the platform language on every backend; end-to-end check of a localized form with satellite assemblies in German and Arabic (right to left) | `claude/localization` | W2 merged (same dialog and control files) | merged into main (translations of the WinForms-NT strings need native-speaker review, docs/LOCALIZATION.md) |
| W10 | Tabbed MDI: an option on MDI containers to show the children as tabs instead of overlapping windows (each child fills the MdiClient, a themed tab strip on top: child Text and Icon, close button, middle-click close, reordering by drag, context menu Close/Close Others/Close All, overflow menu when the tabs do not fit, Ctrl+Tab/Ctrl+Shift+Tab and Ctrl+F4, MdiWindowListItem and LayoutMdi consistent, menu merging and MDI events unchanged), switchable at run time; the default on Android and iOS phones | `claude/tabbed-mdi` | — | merged into main |
| W8 | iOS: full AOT now that `System.Formats.Nrbf` is referenced (the Mono AOT compiler crashed on `System.Private.Windows.Core` without it): drop the interpreter exception, verify in the iOS CI job; push notifications API (`Device.PushNotifications`: registration, token, received/tapped) | `claude/ios-aot-push` | an iOS CI run (needs CI) | merged into main (full AOT verified by CI: smoke runs "AOT only", device builds of both samples; push notifications: iOS checked in the simulator with `xcrun simctl push`, Android pluggable FCM provider, compile-checked) |
| W11 | Pre-painted scroll margin ("slack"): the control dragged or flung on a touch device gets a layer (viewport plus one viewport before and after, painted at idle); the uncovered strips of a scroll step are copied from it; invalidations update it; released when scrolling stops (docs/ARCHITECTURE.md, Painting and scrolling) | `claude/scroll-slack` | — | done on the branch (headless: frames equal to a full repaint, per-step measurements); not run on a device |
| W12 | Accessibility: a per-window accessibility tree from the `AccessibleObject` model (snapshots, change events, actions on the UI thread; item accessible objects of the list controls) and a bridge per backend: UI Automation provider (Win32), NSAccessibility elements (macOS), AccessibilityNodeProvider (Android), UIAccessibility container (iOS); AT-SPI2 (Linux) in W13; keyboard audit of the common controls | `claude/accessibility` | — | done on the branch: Win32 verified by an out-of-process UIA client on CI windows-latest, macOS by tools/mac-smoke on CI macos-latest (elements and AX API), Android on the API 28 emulator (tools/android-a11y), iOS by the iOS CI gallery smoke run; Linux in W13; not tried with the real screen readers |
| W13 | Linux screen readers (Orca): AT-SPI2 bridge of the SDL3 backend over WinForms-NT's own D-Bus client (accessibility bus, registry embedding, Accessible, Application, Component, Action, Value, Text, EditableText and Selection interfaces, Event.Object/Focus/Window signals from the tree events; AT-SPI roles, states and actions in PlatformAccessibilityMapping) | `claude/atspi` | W12 merged | done on the branch: verified on CI ubuntu-latest by tools/linux/atspi-smoke.sh (Xvfb, at-spi2-core, out-of-process libatspi client); not tried with Orca itself; no text attributes or relations |
| W14 | Native X11 backend (`System.Windows.Forms.X11`, derived from WPF-NT's): windows, MIT-SHM presenting, XInput 2, XKB, XIM, RandR scales, XSETTINGS, selections with INCR, XDND, StatusNotifierItem/XEmbed tray, WebKitGTK hosting, the AT-SPI2 bridge shared with SDL3 (`src/Shared/Linux`); NTPlatform picks it with DISPLAY set | `claude/x11-backend` | W13 merged (shared bridge) | done on the branch |
| W15 | Accessibility depth: text navigation (shared text snapshot; UIA TextPattern/TextPattern2, NSAccessibility text attributes, Android movement granularities, iOS reading content, AT-SPI2 Text) and inner items as accessible objects with table semantics (ComboBox items and edit field, DataGridView cells and headers, MonthCalendar days, PropertyGrid entries, ScrollBar parts; UIA Grid/Table, macOS table/row/cell, Android collection info, AT-SPI2 Table/TableCell); upstream UI Automation event members, 49 upstream test members re-enabled | `claude/a11y-depth` | W12, W13 merged | done on the branch: Win32 verified on CI windows-latest (UIA client: text by word/line, caret, grid cell, combo item), Android on the API 28 emulator (tools/android-a11y), Linux by tools/linux/atspi-smoke.sh (SDL3 and X11); macOS and iOS checks written and compile-checked, their CI runs did not get a macOS runner |
| W16 | Audio and video: `MediaPlayer` (component) and `MediaPlayerView` (control: stretch, poster, transport bar, auto-hide, keyboard, touch, full screen, RTL, accessibility, localized texts); the platform media layer ported from WPF-NT (Media Foundation, GStreamer, AVFoundation, Android, headless); Gallery media demo and pages; docs/MEDIA.md | `claude/media-player` | — | done on the branch (headless tests; GStreamer verified on Linux, Android on the emulator; Media Foundation, AVFoundation and iOS checks wait for a dispatched CI run; see docs/MEDIA.md, Verification and Not yet) |
| W17 | CSS-style animations: `System.Windows.Forms.Animation` (Animation, Keyframe, Easing, AnimationHandle, Animate/AnimateTo, presets, CSS parser, Animator extender), layer composition in NTPainter with transformed hit testing, NTAnimationClock with platform frame clocks, top-level window opacity/move/transformed presents, theme animations, reduce motion; Gallery page; docs/ANIMATIONS.md | `main` | — | done on main (headless tests and screenshots; backends compile-checked, iOS written without a workload; not run on the desktops or devices) |
| W19 | Media gaps of W16: captions and subtitles (WebVTT/SRT sidecars, embedded text tracks of every backend, rendering, CC button), stream sources (`MediaPlayer.Open(Stream)`), audio/video/caption track selection, balance on Apple platforms (MTAudioProcessingTap), buffering progress on Windows and Apple platforms, system media controls (SMTC, Now Playing, MPRIS, MediaSession) with `MediaPlayer.Metadata`, picture in picture (AVKit, Android activity, desktop mini form), pooled zero-copy CPU frames; docs/MEDIA.md | `main` | W16 | done on main: headless tests for every API; GStreamer verified here (embedded subtitles, audio track switch, appsrc streams, tags, `--media-features-smoke` on X11 and SDL3 under Xvfb), MPRIS verified on a private session bus with gdbus and busctl; Android (API 28 emulator) verified: captions, stream, MediaSession with media keys, picture in picture; Media Foundation, AVFoundation and iOS compile-checked (iOS against the reference assembly), their checks added to ci.yml/mac.yml (`--media-features-smoke`, SMTC tests) and not run; see docs/MEDIA.md, Verification |
| W18 | Accessibility gaps of W12, W13 and W15: text attributes on every platform (UIA attributes with FindAttribute and ScrollIntoView, NSAccessibility attributed strings, AT-SPI2 attributes, Android spans, iOS attributed values), iOS text input responder for VoiceOver's rotor, AT-SPI2 code point offsets, relations, bus reconnection and panel roles, table spans and row/column selection, ListView details as a table, virtualized large grids, localized accessibility strings, the remaining upstream `uia` tests | `main` | W12, W13, W15 | done on main: headless tests (attributes, code points, relations, localization, tables, virtualization); tools/linux/atspi-smoke.sh run here on SDL3 and X11 (attributes, emoji offsets, relations, panels/fillers, bus restart, ListView table, row selection, a virtualized grid); upstream tests: no `uia` exclusion left (44,111 cases pass); the UIA client test, tools/mac-smoke and the iOS smoke checks were extended and wait for a CI run (not started here); iOS compile-checked against the iOS reference assembly; Android built, not run on the emulator (no KVM here) |

| W20 | Custom title bars: a WPF-compatible `WindowChrome` for forms (client area over the caption and borders, theme border/corners/caption buttons over the content, hit testing with caption band, resize border, grips and hit-test-visible controls, `SystemCommands`, the Win32 `HTMINBUTTON`/`HTMAXBUTTON`/`HTCLOSE` codes, designer serialization), Gallery "Custom title bar" demo; docs/WINDOWCHROME.md | `main` | — | done on main: headless tests (`WindowChromeTests`) and the Win32 mapping tests; macOS, X11 and SDL3 compile-checked, not run on the desktops (drag, snap and the snap layouts flyout over a `SetHitTest(Maximize)` control need a real session); Android and iOS ignore the chrome |

## Follow-ups of W2 for the SDL3 backend

Left for the SDL3 backend (`src/System.Windows.Forms.Sdl`, where W3 works):

- Done: `CompleteComposition` (the composed text is delivered as text input, then `SDL_ClearComposition`), locale
  changes (`SDL_EVENT_LOCALE_CHANGED`), `SDL_HINT_WINDOWS_CLOSE_ON_ALT_F4` = 0 (Alt+F4 is closed by WinForms-NT once).
- `IPlatformWindow.CompleteComposition` (default: nothing): commit the composition (SDL3 has no commit call: send the
  current composition as text input and call `SDL_ClearComposition`).
- Locale changes: done in W9 (`SDL_EVENT_LOCALE_CHANGED` raises `UserPreferenceChanged(Locale)`).
- Alt+F4 is now closed by WinForms-NT itself (after `ProcessCmdKey`/`KeyDown`): on Windows, SDL also turns it into a
  close request (`SDL_HINT_WINDOWS_CLOSE_ON_ALT_F4`, on by default), so the form would be asked twice; set the hint
  to 0. On X11 and Wayland the window manager takes Alt+F4 before the application.
- Drop-down opacity: `SdlWindow.Opacity` calls `SDL_SetWindowOpacity`, which some video drivers do not support for
  popup windows (to check).

## Follow-ups of W5 (web views)

- iOS: `IOSWebView` was written without an ios workload: the first compile and run are the iOS CI job's (fix what it
  reports; the gallery smoke run includes the web page).
- Android: the androidx.webkit document-start path (`WebViewCompat.addDocumentStartJavaScript`, WebView 89+) is
  untested (the API 28 emulator has WebView 66); a hardware keyboard; rotation with a page shown.
- Linux: WPE through the WPE Platform API (`WPEDisplay`/`WPEView`) once distributions enable it (Debian 13's WPE 2.48 has
  only libwpe + WPEBackend-fdo, which the host uses); GPU (dma-buf) frames instead of software rendering; IME
  composition and the page's cursor shape for the offscreen view; a run inside a real Wayland compositor session.

## Follow-ups of W14 (X11 backend)

- A real input method server (IBus, Fcitx) end to end; the XIM preedit code is shared with WPF-NT and unit tested.
- Done: the PRIMARY selection in the text boxes (owned on selection, pasted on a middle click; X11 and SDL3 on
  X11/Wayland, `IPlatformPrimarySelection`); without a compositor, resize zones along the edges of the visible frame
  (the margin cut by the window shape) and the shape following the opaque pixels of every frame; the tray and the
  desktop portal settings on the managed D-Bus client of `src/Shared/Linux` (libdbus-1 no longer used).

## Windows 11 polish

- Done: the shorter caption of maximized windows (`Window.MaximizedCaptionHeight` 22 in the windows11 themes; the
  native reference test waits for a Windows CI run); ClearType text in the text boxes (measured with the unhinted
  advances ClearType glyphs keep, the selection blended per channel, grayscale over transparent backgrounds);
  DirectWrite's enhanced contrast (SDM `Graphics.TextEnhancedContrast`, from the ClearType contrast of Windows, for
  themes that ask for it at 100 %; off in the windows11 themes, whose text it made look bold next to GDI). Waiting for a Windows CI run: the maximized caption and the enhanced contrast next to GDI
  in `NativeReferenceTests`.

## Follow-ups of W17 (animations)

- Run the window animations on the desktops and devices (Win32 layered windows with DwmFlush pacing, macOS with its
  CVDisplayLink, X11 with a compositor, Android, iOS) and tune the theme timings, close animations included, next to
  native windows; check the ghost windows (click-through, no activation) on each backend and the pictures of native
  web views (WebView2 CapturePreview, WKWebView takeSnapshot, WebKitGTK) while an ancestor animates.
- Done (see docs/ANIMATIONS.md): vsync-paced clocks (macOS CVDisplayLink, X11 Present with a RandR-paced fallback,
  SDL3 paced by `SDL_GetCurrentDisplayMode`), SDL3 reduce motion (Windows, macOS, the desktop portal on Linux), theme
  close animations on ghost windows (`Form.Close`, `Menu.Close`, `Dropdown.Close`, `ToolTip.Hide`), popups opening
  upwards or leftwards playing mirrored animations, native web views replaced by their picture during an ancestor's
  animation, transforms mirrored in right-to-left containers with flow-relative `start`/`end` presets, and the list
  form of the shorthand with `animation-composition`.

## Needs the user (hardware, accounts)

- **iOS on a device:** signing and provisioning (an Apple developer account and a device), then running the ios-arm64
  Release build (full AOT), the camera picker and push notifications through Apple's servers (a provisioning profile with
  the Push Notifications capability, an APNs key for the server).
- **Android push notifications:** a Firebase project (`google-services.json`) to run the FCM provider of
  docs/MOBILE-NATIVE.md on a Google Play device.
- **HiDPI on real hardware:** Windows at 125/150/200 % and a Retina Mac (CI runners have scale 1).
- **macOS drag to other applications:** dragging from a WinForms-NT window into another application (CI cannot press a
  real mouse button).
- **Mobile drag and drop on devices:** a drop from another Android app (its drag event and URI permissions) and, on an
  iPad, UIKit lifting a drag started by the long-press probe (its timing) and drops between apps in split view.
- **Scrolling on a phone:** the strip-only scrolling and the pre-painted scroll margin (docs/ARCHITECTURE.md, Painting
  and scrolling) on a device: the feel of a drag and a fling, whether the idle painting of the layer keeps ahead of a
  fast fling, the memory of the layer (about 30 MB) and the release delay.

## WebAssembly (branch `wasm`)

Started as the spike planned here and carried through: WinForms-NT runs in the browser on Mono `browser-wasm`, with full
AOT (`RunAOTCompilation`) or the interpreter; see docs/WASM.md.

- **Backend:** `src/System.Windows.Forms.Browser`: one canvas per top-level surface inside a desktop element,
  presents from WebAssembly memory through `putImageData` of the dirty rectangle (one conversion, no other copy), DOM
  input queued in JavaScript, a hidden textarea for text and IME, the async clipboard API mirrored, file drops and
  file dialogs through the in-memory file system, iframes for the web views, `<video>` for media, HiDPI.
- **Blocking calls (the main risk): solved with JSPI.** The WinForms loop runs inside a `WebAssembly.promising`
  call and waits through a `WebAssembly.Suspending` import, so `ShowDialog`, `MessageBox.Show` and `DoEvents` work
  unchanged, with one thread and no special headers. The worker model (`WasmEnableThreads`) was probed and rejected:
  a blocked .NET thread cannot be reached by the page's calls (only polled shared memory gets through). Needs a
  browser with JSPI (Chrome/Edge 137+).
- **Measured:** AllControls' smoke run passes in the page (132 steps); AOT downloads about 16 MB brotli (the
  interpreter 8.4 MB), repaints the maximized Gallery in 10 ms (interpreter 47 ms), runs the AllControls smoke in
  8 s (interpreter 22 s).
- **Next:** ARIA accessibility tree, printing through the browser, Firefox/Safari checks (Safari lacks JSPI: the
  worker model is the fallback), download size (NativeAOT-LLVM, lazy assemblies).
