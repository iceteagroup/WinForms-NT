# Architecture

## The rule

The controls assembly (`System.Windows.Forms`) contains **no P/Invoke, no COM, no window handles and no window
messages**. A test (`NoNativeCodeTests`) fails the build if a P/Invoke method appears. Drawing goes through
System.Drawing.Managed only.

## Layers

```mermaid
flowchart TB
    app["<b>Application code</b><br/>System.Windows.Forms API"]
    controls["<b>Controls</b><br/>Control, Form, Button,<br/>... ported from<br/>dotnet/winforms, native<br/>parts rewritten"]
    subgraph wm ["Window manager (NT/*)"]
        direction LR
        tlw["<b>NTTopLevelWindow</b><br/>one per top-level<br/>surface: back buffer,<br/>invalid area, input<br/>routing, hit testing"]
        wmgr["<b>NTWindowManager</b><br/>focus, capture, active<br/>window, cursor,<br/>modality, popups"]
        painter["<b>NTPainter</b><br/>paints a control tree<br/>(non-client, background,<br/>foreground, children)"]
        kbd["<b>NTKeyboard</b><br/>key routing (filters,<br/>ProcessCmdKey,<br/>IsInputKey, dialog keys,<br/>mnemonics,<br/>KeyDown/Press/Up)"]
        disp["<b>NTDispatcher</b><br/>the UI thread queue:<br/>Invoke/BeginInvoke,<br/>timers, idle, painting"]
        tlw ~~~ wmgr ~~~ painter
        kbd ~~~ disp
    end
    pal["<b>IPlatform<br/>IPlatformWindow<br/>IPlatformWindowSink</b><br/>Platform/*"]
    subgraph backends ["Backends (assemblies System.Windows.Forms.*)"]
        direction LR
        headless["<b>Headless</b><br/>in the core assembly"]
        win32["<b>Win32</b><br/>assembly *.Win32"]
        appkit["<b>AppKit</b><br/>assembly *.Mac"]
        wayland["<b>Wayland</b><br/>assembly *.Wayland"]
        x11["<b>X11</b><br/>assembly *.X11"]
        sdl["<b>SDL3</b> (the fallback)<br/>assembly *.Sdl"]
        android["<b>Android</b><br/>assembly *.Android"]
        ios["<b>iOS</b><br/>assembly *.iOS"]
        browser["<b>Browser</b> (WebAssembly)<br/>assembly *.Browser"]
        remote["<b>Remote</b><br/>a page shows the<br/>windows; assembly<br/>*.Remote"]
        headless ~~~ win32 ~~~ appkit ~~~ wayland
        x11 ~~~ sdl ~~~ android
        ios ~~~ browser ~~~ remote
    end
    app --> controls --> wm --> pal --> backends
```

## Windowless controls

A control has no native window. Its "handle" is a managed identifier (`Control.Handle`, obsolete) that only maps
back to the control (`Control.FromHandle`). `IsHandleCreated`, `HandleCreated` and `HandleDestroyed` keep their
meaning: the control is realized (attached to a live top-level window).

Each top-level control (a `Form`, a dropdown, a tooltip) owns a platform window and a 32-bit back buffer. Child
controls paint into the back buffer of their top-level window, in z-order: the parent paints first, then its
children from the bottom (`Controls[Count - 1]`) to the top (`Controls[0]`). Transparent back colors need no work:
the parent has already painted underneath.

The non-client area of a control (borders, scroll bars, the form caption) is described by
`Control.NTNonClientPadding` and painted by `Control.NTPaintNonClient`. Scroll bars are managed (`NTScrollBar`)
and report `ScrollEventType` requests like WM_HSCROLL/WM_VSCROLL did, so the scrolling code of Windows Forms is
kept.

## Painting and scrolling

Each top-level window has one back buffer (`NTTopLevelWindow.Surface`, the logical size times the device scale). An
invalidation adds a rectangle to the window's invalid area, kept as a few rectangles (merged when that wastes little
area, collapsed into one beyond eight), so a strip at the bottom of a control and a scroll bar on its right side are
painted separately. At idle each rectangle is painted (`NTPainter.PaintTree`, clipped to it) and the union is presented.

Scrolling a `ScrollableControl` (`SetDisplayRectLocation`) works like `ScrollWindowEx(SW_SCROLLCHILDREN |
SW_INVALIDATE)`: `Control.NTScrollChildren` moves the pixels already drawn inside the back buffer
(`NTTopLevelWindow.ScrollSurface`), moves the children without invalidating them, and invalidates only the uncovered
strip; the overlay scroll indicators and the rounded window corners, which do not scroll, are repainted where they are
drawn and where their moved pixels went (a horizontal indicator moved up by a vertical scroll otherwise leaves a copy of
itself above its strip at every step: after a slow fling, a band of repeated rows along the bottom edge). Pending
paints in the area are painted first. At a fractional device scale the shift is the difference of the rounded device
positions of the content, and the painter draws the children of a `ScrollableControl` that scrolls at the rounded device
position of its content origin (`NTPainter.ScrollSnap`: a translation of less than a device pixel inside a container,
the clip of the client area outside it; it follows the old position while what is pending is painted before the move),
so moved pixels, painted strips and a repaint agree: shapes exactly, text within the float rounding of the
eighth-of-a-pixel glyph masks. (Painted at the exact fractional position, the strips uncovered one logical pixel at a
time came out at different sub-pixel phases, and text built from them had repeated or missing rows.) The control's own
client painting (its background) is not moved. The pixels are not moved, and everything is invalidated as before, when
something that does not scroll is drawn over the area: a sibling above the control or above an ancestor, a background
image, a transparent background, a region, a control painting after its children.

**Pre-painted scroll margin.** The uncovered strip still costs a paint of whatever enters the viewport (charts) in the
frame of the step. The control being dragged or flung with a finger (`NTTopLevelWindow.TouchPan`) therefore gets a
layer of its own (`NTScrollLayer`, `NT/NTScrollLayer.cs`): its content (client area and children, without what is
drawn over it) painted into a bitmap covering the viewport plus one viewport before and after it on each axis it
scrolls (a quarter of a viewport for the mouse wheel of the browser and remote backends, `NTScrollLayer.BeginWheel`:
a step uncovers a few lines; a finger on that layer widens it) (at most three viewports and 40 MB: about 30 MB for a full-screen panel on a 1080x2400 phone), painted at idle
in bands of at most half a viewport, the nearest to the viewport first, for at most 6 ms per idle pass. A scroll step
still moves the back buffer pixels; when the window then paints the uncovered strip, `NTPainter` asks the layer at the place of the owner in the
z-order (`NTScrollLayer.TryCompose`): if the layer holds the pixels the owner would paint there, they are copied, and
what is drawn over the owner (overlay scroll indicators, siblings, window corners) is painted over the copy as usual.
Otherwise (not painted yet, invalid, beyond the margin) the strip is painted as before. `WINFORMS_NT_SCROLL_LAYER`
selects when a layer is used: `touch` (default), `always` (every `ScrollableControl` that scrolls by moving pixels:
desktop tests and measurements) or `off`.

- **Coordinates.** The layer is a piece of a "reference surface": the back buffer, unbounded, with the content at the
  offset it had when the layer was created. Surface and reference device pixels differ by the difference of the rounded
  device offsets, the rule `ScrollSurface` uses to move pixels, so a copy lands where moved pixels land; every band is
  painted with the content origin at the same place, rounded to a device pixel like the surface, so a copy is what a
  repaint draws (the rows on the edges of the viewport may keep a pixel of a child's border that a repaint clipped there
  loses: SDM ends a clipped line a row short). SDM clips and
  fills by pixel centers (top-left inclusive): the owner paints exactly the device pixels whose centers are in its
  visible client rectangle (`NTScrollLayer.CenterRect`), all of them (opaque background), so at a fractional scale the
  edge pixels are copied too, with no repaint of the owner.
- **Painting a band.** The owner's display rectangle and its children are placed at a virtual scroll position that
  brings the band into the client area (fields only: no event, no layout), the owner's tree is painted into the layer
  without its overlay indicators, and the positions are restored. Invalidations raised meanwhile are replayed after.
- **Invalidation.** Invalidations inside the owner's subtree mark the layer before they are clipped to the viewport (a
  chart below the viewport that changes is repainted in the layer); invalidations from outside it mark what they cover
  of the visible client area, all of the layer when they cover all of it (`InvalidateAll`, theme changes). The strips of
  a scroll, the overlay indicators and the window corners do not change the content and are ignored. A scrollable
  control inside the owner that moves its own pixels marks its area. A part of the layer that is invalid is painted
  normally until the layer is painted again.
- **Lifetime.** One layer at a time. It follows the viewport (moved, keeping the overlap, when the viewport comes within
  half a margin of its edge) and is released 600 ms after the last scroll step, when the pixels cannot be moved (the
  fallback above), and when the scale, the client size or the display size of the owner change. Only
  `ScrollableControl`s get a layer (panels, forms, user controls, tab pages): lists, grids and text boxes scroll by
  repainting themselves.
- **Not covered by the layer:** mirrored (right-to-left layout) owners, owners with child windows (ErrorProvider) or a
  region; native child views (web views) are not in the back buffer anyway.

## Animations

CSS-style animations (`System.Windows.Forms.Animation`, docs/ANIMATIONS.md) are composed by the painter, not by the
platform:

- **Visual properties** (opacity, translation, scale, rotation, clip) give the control an `NTControlVisual`
  (`Control.NTVisual`). While an animation runs, `NTPainter.PaintAnimated` (`NT/NTPainter.Animation.cs`) composes the
  control from a layer (its subtree painted once at the device scale, then only where invalid) at its place in the
  z-order, through the transform, with a color matrix for the opacity and the clip as source rectangle. A frame
  invalidates the old and the new transformed bounds only. Invalidations inside the subtree mark the layer and are
  mapped to where they are drawn (`NTControlVisual.MapInvalidation`, through every animated ancestor, from
  `NTInvalidateClient` and `NTInvalidateInParent`). A transform held after the end is applied to the normal painting
  (a container with the transform, no layer).
- **Hit testing and mouse coordinates** go through the inverse transforms (`NTTopLevelWindow.HitTest`,
  `Control.NTSurfaceToWindow`, `NTIsTopMostAt`); a control held at opacity 0 takes no input.
- **Scrolling**: while an animation runs in a window, scrolls repaint instead of moving pixels
  (`NTCanScrollPixels`), and an animation that starts releases the scroll layer of its window.
- **Top-level windows**: `NTTopLevelWindow.SetAnimationPresentation` sets the native opacity, moves the native window
  by the translation (the control's bounds stay; platform moves are corrected) and presents the surface scaled and
  rotated on a transparent background when the window has per-pixel alpha.
- **Clock**: `NTAnimationClock` ticks the players once per display frame with the frame's time, from
  `IPlatform.FrameClock` (`IPlatformFrameClock`: Choreographer on Android, CADisplayLink on iOS, a `DwmFlush` thread on
  Win32 through the core's `ThreadFrameClock`, the Present extension on X11 and CVDisplayLink on macOS through
  `DisplayLinkFrameClock`, a `PacedFrameClock` at the display's refresh rate on SDL3 and as the fallback of the display
  links) or a 16 ms dispatcher timer; idle when nothing animates.
  `HeadlessFrameClock` is a manual clock for tests. `IPlatform.PrefersReducedMotion` (and `AnimationSettings`) makes
  animations jump to their end.
- **Themes and Animator**: `NTThemeAnimations.BeforeShow` (called by `NTShowTopLevelWindow` before the native window
  is shown) starts the `Animator` show animation of a top-level control or the theme's `Form.Show`, `Menu.Open`,
  `Dropdown.Open` or `ToolTip.Show` (`Control.NTThemeShowAnimationName`), mirrored for a popup that opened upwards or
  leftwards (`NTThemeAnimations.Orient`, from `Control.NTPopupAnchor`). `Animator` defers `SetVisibleCore(false)`
  and the end of `Form.NTClose` (`NTFinishClose`) until a `HideAnimation` completes.
- **Ghosts**: `NTThemeAnimations.BeforeHide` (from `SetVisibleCore(false)` and `DestroyHandle` of a shown top-level
  control) captures the last frame (`NTTopLevelWindow.CaptureFrame`) and shows an `NTGhostWindow` (a tooltip-kind
  platform window owned by nothing) that plays the theme's `Form.Close`, `Menu.Close`, `Dropdown.Close` or
  `ToolTip.Hide` and disposes itself; the real window closes synchronously.
- **Native child views**: `NTWebViewSite` hides a native web view while the control or an ancestor is composed
  (`NTControlVisual.IsTransformedForNativeViews`) and paints its picture (`CaptureAsync`) in the layer meanwhile.
- **Right to left**: the values of each animation are mirrored in a mirrored container (and flow-relative ones in
  right-to-left text) before they are composed (`AnimationValues.MirroredHorizontally`); hit testing in a mirrored
  parent uses the transform seen in the parent's mirrored coordinates.

## Overlay scroll bars

`Application.ScrollBarMode` (`Auto`, `Classic`, `Overlay`; WinForms-NT extension, `Application.ScrollBars.cs`) selects
mobile-style scroll bars. `Auto` (the default) follows `IPlatform.PrefersOverlayScrollBars` (a default interface
member, `false`; the Android and iOS backends return `true`; `HeadlessPlatform.PrefersOverlayScrollBars` is settable for tests).

- **No layout space.** In overlay mode `SystemInformation.VerticalScrollBarWidth`/`HorizontalScrollBarHeight` (and the
  `ForDpi` variants) return 0, so every layout computation (non-client paddings, AutoScroll, `NTListBox`, TreeView,
  the DataGridView layout and its zero-thickness `HScrollBar`/`VScrollBar` children, the modern controls'
  `PlanningScrollBar`/`WorkflowScrollBar`) reserves nothing. Widgets that are merely sized like a scroll bar (standalone
  `HScrollBar`/`VScrollBar` default size, the combo box button, TrackBar) use `SystemInformation.NTClassicScrollBarSize`.
- **Same scroll logic.** The owners keep their `NTScrollBar` (range, page, position) and their scrolling code; only the
  presentation changes. A bar is attached to the control it decorates with `NTScrollBar.AttachOverlay(host, shown,
  track)` (`NT/NTScrollBar.Overlay.cs`): it then paints nothing in the non-client area and has a zero thickness, so it
  is never hit: clicks at the edge reach the content. Wheel, keyboard, code and touch (bridged to wheel/scroll by the
  host) still scroll.
- **Indicator.** `NTPainter` paints the attached bars of a control (`Control.NTOverlayScrollBars`) after its children
  and its after-children pass: a 3 px rounded thumb (no track, no arrows), 2 px inside the right (bottom) edge of the
  track, in the theme's `ScrollBar.Overlay` color or the window text color with alpha. It appears when the position
  changes and when the track size changes (first paint, resize), stays 1 s (`OverlayHoldTime`) and fades out with an
  `NTTimer` (30 ms steps, only the indicator strip is invalidated). With both bars shown the corner is left free.
- **Mode switch.** Changing the mode relays out every window like a theme change (`NTTheme.OnMetricsChanged`):
  `Control.NTOnMetricsChanged` lets controls with cached scroll layout (ListBox, combo list popup, TreeView,
  DataGridView) recompute it before the non-client areas are updated.

## HiDPI (device scale)

**Screen coordinates for System.Drawing** (`NT/NTScreenCoordinates.cs`). WinForms-NT's screen coordinates are logical
everywhere (`MousePosition`, `Cursor.Position`, `Screen.Bounds`, `PointToScreen`); SDM's are the window system's
(`Graphics.CopyFromScreen`: physical pixels on Windows and X11, points on macOS). When the platform is chosen,
WinForms-NT installs SDM's `ScreenCoordinateConverter.Current` with the platform's monitors (`IPlatformScreenCoordinates`:
Win32, X11, SDL except on Wayland; `ScreenLayout`, per monitor: a block keeps the scale of the monitor it starts on), so
`CopyFromScreen(Control.MousePosition, ...)` copies what is under the mouse on a scaled screen without the caller
converting. macOS needs none (points are logical units there); Wayland, Android, iOS, browsers and the remote backend
have no screen SDM can capture in the application's coordinates. A converter the application set itself is kept.
`ScreenCoordinatesTests`.

Controls work in **logical units** (96-DPI WinForms pixels: bounds, layout, input coordinates, the caret). A platform
window reports its `IPlatformWindow.Scale` (surface pixels per logical unit: 2 on a Retina display, the density on
Android, e.g. 2.625, the screen scale on iOS, 2 or 3) and `NTTopLevelWindow` allocates the back buffer at the logical size times the scale (rounded up),
then paints it through `ScaleTransform(scale)` + `BeginContainer()` (`CreateScaledGraphics`), so the painter's and the
applications' `ResetTransform`/`ResetClip` stay in logical units and text and shapes are rasterized at device
resolution. At a fractional scale the edges of a logical rectangle fall inside device pixels, where SDM strokes and
fills round differently: the repainted area is snapped to whole surface pixels (an outer device clip, and the logical
dirty rectangle grown to cover it) so that partial repaints (a blinking caret) leave no seams. `Present` receives
surface pixels; `Control.CreateGraphics`, the reversible (XOR) drawing and `OnScaleChanged` (re-allocation) follow the
scale; `OnScaleChanged` also places the native web views of the window again at once (their logical bounds did not
change, the hosts convert them with the new scale: see "Web views"). `DeviceDpi` stays 96. The headless platform takes
`WindowScale` (and `HeadlessWindow.SetScale`) for tests.

**Whole device pixels** (`NT/NTPixelGrid.cs`). A 1 pixel line at an integer logical position covers 1.5 device pixels
at 150 %: drawn sharp at some positions, blurred over two rows or with a missing row at others. `NTPixelGrid.Of(g)`
maps the logical coordinates of the graphics being painted (its transform, `NTPainter.CurrentDeviceScale` and the
scroll snap) to surface pixels; the window border and margin, the caption button backgrounds and glyphs
(`NTClassic.DrawCaptionGlyphCrisp`: size and strokes rounded to device pixels, the glyph starting on a pixel
boundary, the close diagonals corner to corner, rounded squares as fills with anti-aliased corners), the 1 pixel
borders of theme parts (check boxes, buttons, fields) and the arrow glyphs are drawn on it. A stroke is
`max(1, floor(width * scale + 0.25))` device pixels: 1 at 125 % and 150 %, 2 at 175 % and 200 %
(`ChromeCrispnessTests`).

**Control borders** (`NTPixelGrid.DrawFrame`, `FillSnapped`, `ToDeviceByCenters`, `NTBorders.FillInsideBorder`). The
1 pixel borders of controls (buttons and other theme parts, text, list, combo and up-down boxes, `FixedSingle` borders,
group boxes) and the fills inside them are snapped to the device pixels whose centers they cover, the pixels SDM fills
and clips (`left <= center < right`), so they agree with the clip of the control at every position, and they are
`ControlStrokePixels` = `max(1, floor(width * scale))` pixels wide: 1 up to 199 %, 2 from 200 %, which always fits in
the 1 pixel non-client band of the control (at 175 % that band covers 1 or 2 pixel centers depending on the position).
Before, a 1 pixel pen at a fractional position covered one pixel on one side and two half-blended on the other (even at
200 %: 1 left, 2 right), a right or bottom border at a half pixel fell outside the clip and disappeared, and the fill of
buttons spilled half a pixel outside their border (a Windows 11 screenshot at 125 % showed buttons with a light 2 pixel
left edge and a dark 1 pixel right edge). `BorderCrispnessTests` measures the four sides, their color, the inside and
the corners of buttons, text, combo (both styles), up-down, list and group boxes and panels at 100 to 200 %.

![Button and field borders at 125 and 150 %: a Windows 11 screenshot before, headless after (2x)](images/control-borders-hidpi.png)

A scale change (`OnScaleChanged`) renders exactly like a form created at the new scale
(`DpiChangeTests`). `Gallery --shot <png> --scale <s> [--mdi [max]]` with `WINFORMS_NT_PLATFORM=headless` renders
the windows at a scale over a checkered desktop (transparent pixels inside a window show).

### Desktop (SDL3)

SDL window coordinates are not logical units: they are physical pixels on Windows (SDL 3 declares per-monitor v2 DPI
awareness; `SdlPlatform` also sets the `SDL_WINDOWS_DPI_AWARENESS=permonitorv2` hint explicitly) and on X11, and points
on macOS and Wayland. Windows are created with `SDL_WINDOW_HIGH_PIXEL_DENSITY`, so a Retina or fractional-scale Wayland
window gets all its pixels. Two numbers describe a window:

- `Scale` (surface pixels per logical unit) = `SDL_GetWindowDisplayScale` (pixel density × display content scale):
  1.5 at 150 % on Windows, 2 on a Retina Mac, the Xft.dpi/`SDL_VIDEO_X11_SCALING_FACTOR`/`GDK_SCALE` scale on X11, the
  output scale on Wayland.
- the *factor* (SDL window units per logical unit) = `Scale / SDL_GetWindowPixelDensity`: the content scale where
  window units are pixels (Windows, X11), 1 where they are points (macOS, Wayland), so one formula covers every driver.

Everything that crosses the SDL boundary is converted with the pure helpers of `DesktopScaling` (core assembly, unit
tested in `DesktopScalingTests`): window sizes and minimum/maximum sizes (rounded up like the back buffer, read back
with the inverse so that sizes do not drift), mouse, wheel and drop positions and `SDL_SetWindowHitTest` points
(divided, floored), the IME caret rectangle of `SDL_SetTextInputArea` (covering), custom cursors (the image and hot
spot resampled to window units, nearest neighbor at whole scales, plus an alternate image at the device scale where
the pixel density does the scaling) and the texture, which is the surface size in pixels and drawn 1:1 when it differs
from the window's pixel size only by rounding. Native values that did not change keep their logical values.

Screen positions (window placement, popups, `Screen` bounds, `Cursor.Position`) go through `ScreenLayout`, the virtual
desktop in logical units built from the SDL displays: each monitor's factor is its content scale (or the override
divided by its pixel density), its logical size is its native size divided by it, the primary monitor keeps its origin
(divided by its factor), and each other monitor that touches a placed one in native coordinates is placed against the
same edge in logical coordinates (its offset along the edge converted by the placed monitor's factor), so adjacent
monitors of mixed scales stay adjacent without gaps or overlaps; a monitor that touches none is placed at its native
origin divided by its factor. A uniform scale is a plain division (the identity at 1). Points map through the monitor
that contains them (or the nearest), `PlatformScreen.Scale` is the monitor's scale. On macOS and Wayland the factors
are 1 and screen coordinates are unchanged.

Per-monitor changes: `SDL_EVENT_WINDOW_DISPLAY_SCALE_CHANGED`, `PIXEL_SIZE_CHANGED` and `DISPLAY_CHANGED` (and every
move/resize) re-read the scale; when the factor changed, the native window is resized to keep its logical size (Windows
already applies the suggested rectangle of WM_DPICHANGED to resizable windows; X11 needs it), and `OnScaleChanged`
reallocates the back buffer and repaints. Display events (added, removed, moved, content scale, usable bounds) rebuild
the layout. A popup or tooltip is sized with the factor of the monitor it opens on and corrected with the scale SDL
reports once it exists.

`WINFORMS_NT_SCALE` (a number or a percentage: `2`, `1.5`, `150%`) forces `Scale` for all windows and screens (the
factor becomes the override divided by the pixel density): useful under Xvfb, for screenshots, or to enlarge the UI.
Without it, an X11 desktop scale can also be emulated with `SDL_VIDEO_X11_SCALING_FACTOR` or `Xft.dpi`.

#### Clipboard and drag and drop (SDL3)

The formats exchanged with other applications are MIME types, mapped by `SdlDataFormats` (pure, unit tested in
`SdlBackendTests`): text (`text/plain;charset=utf-8`, `UTF8_STRING`, `text/plain`, `TEXT`, `STRING` in Latin-1),
`text/html` (the CF_HTML header that `DataFormats.Html` carries is removed on the way out and added on the way in; UTF-16
HTML from browsers is detected), `text/rtf` and `application/rtf`, `image/png` (other image types offered, BMP, JPEG,
GIF, TIFF, WebP, are decoded with SDM and converted to PNG), and file lists as `text/uri-list` (percent-encoded UTF-8
`file://` URIs; links that are not local files become text when there is no text) plus `x-special/gnome-copied-files`
for file managers.

**Clipboard** (`SdlClipboard`): `SetContent` publishes every format at once with `SDL_SetClipboardData` (one data
callback that encodes a type on request and keeps the native copy until SDL's cleanup callback); reading uses
`SDL_GetClipboardMimeTypes` and `SDL_GetClipboardData`. SDL does the selection protocol on X11 (including INCR reads) and
the data device on Wayland. The cleanup callback also tells when another application took the clipboard
(`IsOwnedByApplication`); `Clear` (data only this application understands) publishes a private type for that reason.
While the application owns the clipboard, reads return its own content without a round trip.

**Drag and drop on X11** (`X11DragDrop`, the XDND protocol version 5 in `Xdnd` (pure, unit tested) and libX11 calls in
`X11Native`). SDL's built-in XDND only reports a drop of files or text, accepts everything as a copy and gives no data
before the drop, so the backend replaces it: `SDL_SetX11EventHook` takes the XDND client messages addressed to the
WinForms-NT windows, and the selection events of a hidden input-only helper window, before SDL sees them. The hook only
queues; the work runs at the end of `ProcessEvents` (outside SDL's event pump).

- Drop target: XdndEnter records the source and its types (`XdndTypeList` when more than three); on the first
  XdndPosition the data is converted from `XdndSelection` into the helper window (synchronously, 2 s per type, INCR
  transfers read chunk by chunk) for every format WinForms-NT understands, then `IPlatformDropTarget.OnDragOver` runs
  with the content, the key state of `XQueryPointer` and the allowed effects (the proposed action, the source's
  `XdndActionList`, and copy), and XdndStatus answers with the accepted action (or a refusal), asking for a position
  message on every move; XdndLeave becomes `OnDragLeave`, XdndDrop `OnDragDrop` and XdndFinished reports whether the
  drop was performed and its action.
- Drag source (`IPlatform.DragSource`): the helper window owns `XdndSelection` (with a server timestamp), publishes
  `XdndTypeList` and `XdndActionList`, and answers conversions (`TARGETS` and each MIME type; data is written whole, up
  to the maximum request size, 16 MB with BIG-REQUESTS). The drag loop pumps SDL events (mouse and keyboard events are
  not dispatched to the controls meanwhile) and polls `XQueryPointer` (SDL reads the pointer through XInput 2, so core
  pointer events cannot be relied on): the deepest window under the pointer carrying `XdndAware` (or `XdndProxy`) gets
  XdndEnter/Position/Leave, one position at a time as the protocol asks; the windows of this application are reached
  directly through their `IPlatformDropTarget` with the original data object. The proposed action follows the
  Windows modifiers (Ctrl copies, Shift moves, Ctrl+Shift or Alt links), copy otherwise; the accepted action of
  XdndStatus is the effect shown through `GiveFeedback` and the cursor (the cursor theme's `dnd-copy`, `dnd-move`,
  `dnd-link`, `dnd-no-drop` through libXcursor, else the core cursor font) on a pointer grab, or on the source window
  when the implicit grab of the pressed button cannot be replaced. Releasing the button sends XdndDrop and waits for
  XdndFinished (10 s; no answer means nothing was done, so a move never deletes data that did not arrive); Escape
  cancels. The release that ends a drag is not delivered to the controls.

`WINFORMS_NT_XDND=sdl` turns this off and keeps SDL's own handling.

**Wayland and other SDL drivers**: drops come from SDL's drop events (`SDL_EVENT_DROP_BEGIN/POSITION/FILE/TEXT/
COMPLETE`, through SDL's `wl_data_device`): SDL tells the position but not the data before the drop, and accepts only
files (`text/uri-list`) and text as a copy, so the controls see the drag when it is dropped (DragEnter, DragOver and
DragDrop at once through `IPlatformDropTarget.OnDragDrop`) with the files or the text. There is no native drag source
(`DragSource` is null): `DoDragDrop` runs the in-process drag loop between the application's windows. A native Wayland
data device (feedback during the drag, every format, dragging out) would need a second `wl_data_device` next to SDL's
on the same seat, with SDL's answers to the same offers conflicting; it is left out.

## Touch and on-screen keyboards

Touch backends turn fingers into mouse, wheel and right-button events with the help of `NTTopLevelWindow.Touch.cs`:
`GetTouchPanTarget(point)` is the control a drag should scroll (the control under the finger or the nearest parent with
`Control.NTTouchScrolls`: a control that can scroll on some axis in some direction (`NTCanScrollFurther`), and for
controls that do not say, the controls that scroll on the wheel and those with a visible `ScrollBar` child;
`NTIsTouchDragged` makes scroll bars, track bars and splitters dragged instead; a ComboBox or a MonthCalendar, whose
wheel changes the value, do not scroll), `TouchPan` sends the finger movement as wheel deltas, one axis at a time, through
`ScrollChain`, `HasContextMenuAt` decides whether a long press is a right click, and `CancelMouse` abandons a press
(WM_CANCELMODE). The mouse events a finger turns into say so: `MouseEventArgs.Source` is `Touch` (or `Pen`, `Mouse`),
and `Control.LastPointerSource` tells it in `Click` handlers (`NTPointerInput`, docs/TOUCH-GESTURES.md). The
fingers themselves are recognized by `NTTouchInput` (`NT/NTTouchInput.cs`), one per backend (Wayland, WebAssembly,
remote; Android and iOS still have their own): taps, pans, flings, long presses and pinches. Before translating them it
raises the gesture events of the controls (`Control.Gestures.cs`: `LongPress`, `Swipe`, `Pan`, `Pinch`, `Rotate`,
`TouchDown`/`TouchMove`/`TouchUp`; `Form.EdgeSwipe`), bubbling from the control under the finger; a control that sets
Handled in the Began phase takes the gesture. Untaken, a pinch is Ctrl+wheel notches to the nearest control that zooms
with them (`Control.NTTakesPinch`), never a scroll. Pull to refresh holds an overscroll (`NTOverscroll`) with a spinner
drawn in its gap until the refresh completes.

**Overscroll** (`NTOverscroll`, `NT/NTOverscroll.cs`): a rubber band, as on iOS and in the browsers of phones. A pan
step that no control takes (the pan target and its parents are all at their end that way) pulls the outermost control
that scrolls on that axis and is at its end, with a resistance that grows with the distance (UIScrollView's curve:
`(1 - 1 / (x * 0.55 / d + 1)) * d` for x pixels of finger in a viewport of d); a step back first takes back the pull.
Lifted (`NTTopLevelWindow.TouchPanEnd`), the content springs back (critically damped, about 300 ms); a fling step that
is not taken makes `TouchPan` return false, the backend stops its fling and the content bounces off the end at the
fling's speed. The scroll position does not change: the window presents the control's client area moved, with the
most common color of the edge the content leaves in the gap (`NTTopLevelWindow.SetOverscroll`, from a copy of the
surface: the surface itself is untouched, so paints meanwhile stay right). A backend opts in with
`NTOverscroll.Supported` when it calls `TouchPanEnd` and stops its fling: the remote, browser, Android and iOS backends;
`WINFORMS_NT_OVERSCROLL=off` turns it off.

**Scroll chaining** (`NTTopLevelWindow.ScrollChain`), as on the web and in native mobile toolkits: each axis of a pan
or fling step goes from the pan target up its parents to the first control that can still scroll that way.
`Control.NTCanScrollFurther(vertical, forward)` answers `false` at the end in that direction or on an axis the control
does not scroll (those are skipped), `true` when it can (it gets the movement), `null` when the control does not say
(it gets the wheel event as before, and passes it on when it does not handle it: custom controls with wheel handlers
keep working). It is implemented by `ScrollableControl` (Panel, FlowLayoutPanel, TableLayoutPanel, UserControl, Form,
TabPage: the display rectangle; on an axis without a scroll bar it is `false` when the other axis scrolls, so the
Windows Forms wheel fallback that turns a vertical wheel into a horizontal scroll is not used and a vertical pan on a
horizontal strip goes to its parent), `ListBox`/`CheckedListBox`, `TextBoxBase` (multiline text and rich text boxes),
`TreeView`, `ListView`, `DataGridView` and the modern controls with a `WorkflowScrollBar`; by default from a visible
`ScrollBar` child (PropertyGrid's grid). So a list scrolled to its end passes the rest of the pan, and of the fling, to
the panel or page around it, and a control that cannot scroll on an axis never blocks its parents on that axis.
Controls that scroll by lines give `NTTouchLineHeight` (an item, a row, a text line): the finger's pixels are turned
into whole lines (`120 / MouseWheelScrollLines` wheel units each) with the remainder kept, so a list follows the finger
instead of moving one line per touch event. Horizontal pans on TreeView and ListView still use their wheel step. The
browser backend also chains the wheel (`ChainedMouseWheel`, as a web page does); the desktop backends keep the Windows
Forms wheel (the control under the mouse takes it, at its end too). `ScrollChainTests` covers it.

A fling (the finger lifted while moving) is shared by the Android, iOS and browser backends (`NT/NTFling.cs`). The velocity of the
finger (`NTVelocityTracker`) is the least-squares slope of its positions over the last 80 ms of movement, zero when it
stood still for 40 ms before the lift; flings start from 0.1 logical pixels per millisecond. `NTFling` gives the offset of
the content as a function of time: `dv/dt = -(v + k) / T` (an exponential decay with time constant `T`, 325 ms on Android
and 500 ms on iOS like their scroll views, plus a constant part `k` = 0.08 px/ms that ends it in finite time), stopped at
0.04 px/ms. The backends drive it from the display's frame callbacks (`Choreographer` on Android, `CADisplayLink` on iOS)
(`requestAnimationFrame` in the browser) with the frame time, and each frame moves by the rounded curve minus what was moved (`NTFling.Step`): every frame shows
the position of the curve at that frame whatever the refresh rate, and the end does not creep in one-pixel jumps every
few frames. (A 16 ms timer moved by velocity x 16 per tick: against a 120 Hz display that showed 2, 0, 2, 0 pixels per
frame.) The scroll position stays in whole logical pixels (2 to 3 device pixels on a phone): moving it in device pixels
would change every scrolling control (integer scroll positions, display rectangles, scroll bars), so the curve and the
frame pacing keep the logical steps even instead. `FlingTests` measures the pacing of both.

`IPlatformWindow.SetTextEditing(editing, caret)` (a default no-op) tells the platform whether the focused control edits
text (`Control.NTAcceptsTextEditing`: an editable `TextBoxBase`, including the edit of NumericUpDown and the grid and
property grid editors, and the edit field of a `ComboBox`); touch platforms show their keyboard while it is true and
`NTTopLevelWindow.ScrollFocusedControlIntoView` keeps the control visible when the window shrinks above the keyboard.
A tap outside the text editor ends the editing, as in native mobile applications (`NTTopLevelWindow.TouchFocus.cs`, only
without a mouse: `SystemInformation.MousePresent` false): a tap on something that does not take the focus (the empty area
of a form or a container, a label, a picture) moves the focus from the editor to its container, so the keyboard closes and
the editor's Leave/Validating/Validated events run. A tap on the editor, on a part of a ComboBox or an UpDown it belongs
to, or on a control that takes the focus (a button, another editor) keeps the normal focus handling.

## Choosing the platform

The platform is chosen as in WPF-NT (`WpfNt.Platform.PlatformServices`), by `NTPlatformSelection`
(`src/System.Windows.Forms/NT/NTPlatformSelection.cs`), in this order:

1. **`Application.SetPlatform(platform)`.** The Android, iOS and browser hosts (`WinFormsActivity`,
   `WinFormsApplicationDelegate`, `BrowserApplication`) set theirs before anything else, and an application can set one.
2. **The AppContext switch `System.Windows.Forms.Platform`, else the variable `WINFORMS_NT_PLATFORM`.** The value is a
   short name, in any case: `Headless`, `Win32` (alias `Windows`), `Mac` (alias `MacOS`), `X11`, `Sdl`, `Android`,
   `iOS`, `Browser`, `Wayland`, `Remote` (never a default candidate: [REMOTE.md](REMOTE.md)); or the
   assembly-qualified type of a backend outside WinForms-NT
   (`"Acme.Platform.AcmePlatform, Acme.Platform"`: it implements `IPlatform`, has a public parameterless constructor,
   and is referenced by the application or only copied next to it). The switch is set in the project:
   `<RuntimeHostConfigurationOption Include="System.Windows.Forms.Platform" Value="Sdl" />`. A backend asked for is
   the only one tried.
3. **The default candidates of the system**, each tried in turn:

   | System | Candidates |
   |---|---|
   | Windows | Win32, Sdl |
   | macOS | Mac, Sdl |
   | Mac Catalyst | Mac |
   | iOS, Android, the browser | iOS, Android, Browser (their hosts set the platform first) |
   | Linux, FreeBSD: an X11 session (`DISPLAY` only) | X11, Sdl |
   | Linux, FreeBSD: a Wayland session (`WAYLAND_DISPLAY` only) | Wayland, Sdl (SDL's own Wayland client) |
   | Linux, FreeBSD: Wayland with XWayland (both set) | Wayland, X11 (through XWayland), Sdl |
   | the same, when the application ships System.Windows.Forms.WebView.Linux, WebKitGTK 6.0 is installed and WPE WebKit 2.0 is not (Ubuntu 24.04, Fedora) | X11 (through XWayland), Wayland, Sdl: web views need X11 there |
   | Linux, FreeBSD: no display (neither set) | none: headless |

   On a Wayland session the native Wayland backend comes first (see "Wayland backend": windows, popups, input and touch,
   scales, cursors, the clipboard, drag and drop with other applications, the StatusNotifierItem tray, WPE web views;
   the PRIMARY selection, screen capture, tablets). When it cannot
   start (an old libwayland, no libxkbcommon, a compositor without `xdg_wm_base`), X11 is tried next through XWayland
   when `DISPLAY` is set too, then SDL (a Wayland client of its own). X11 comes before SDL there, where WPF-NT tries SDL
   first: the X11 backend is the one verified on desktops (drag and drop both ways, the tray, WebKitGTK web views, XIM
   compositions, AT-SPI2), while SDL's Wayland clipboard and drops are compile-checked only and it has no native Wayland
   drag source (docs/STATUS.md). `WINFORMS_NT_PLATFORM=X11` (XWayland) or `Sdl` chooses one of them, for instance for
   WebKitGTK web views or the XEmbed tray of an older panel.

**Discovery.** A backend is the assembly `System.Windows.Forms.<Name>`, loaded by name (or, when it is only copied
next to the application and not in its deps.json, from the application's folder), with its entry point declared
by an attribute: `[assembly: WinFormsPlatform(typeof(SdlPlatform))]` (`WinFormsPlatformAttribute`, in
`System.Windows.Forms.Platform`; its type parameter is annotated with `DynamicallyAccessedMembers(PublicParameterlessConstructor)`,
so the lookup is trimming-safe). Every backend declares one (Win32, X11, Wayland, Mac, Sdl, Android, iOS, Browser, Remote);
`NTPlatformSelection` names no type. The Android and iOS platforms are created by their hosts with arguments; their
parameterless constructors throw `PlatformNotSupportedException` saying so.

**Failing over.** A backend that is present but cannot run here throws `PlatformNotSupportedException` from its
constructor: Win32 or AppKit on another system, X11 without `DISPLAY`, without libX11 or with a display it cannot open,
Wayland without `WAYLAND_DISPLAY`, libwayland-client or libxkbcommon, or with a compositor it cannot reach or that lacks
`wl_compositor`, `wl_shm` or `xdg_wm_base`, AppKit not loadable, SDL 3 not installed or without a video device (no
display, the compositor unreachable), the browser platform outside WebAssembly. Only that exception makes the next candidate tried; any other exception is a
bug in the backend and propagates.

**Headless only without a display.** The headless platform is used when it is asked for, or when there is no display
at all: Linux and FreeBSD without `DISPLAY` and `WAYLAND_DISPLAY`, Windows without an interactive desktop
(`Environment.UserInteractive` false: a service). macOS has no reliable test and always tries its backends.
`WINFORMS_NT_HEADLESS_SCREEN` (`WIDTHxHEIGHT`) and `WINFORMS_NT_SCALE` configure it. With a display and no backend
that can start, the application fails instead of running invisibly.

**The messages** (`PlatformNotSupportedException`, or `InvalidOperationException` for a value that is no platform):

| Situation | Message |
|---|---|
| A backend asked for, not deployed | `WinForms-NT: WINFORMS_NT_PLATFORM=X11, but System.Windows.Forms.X11.dll is not next to the application.` |
| A backend asked for, cannot start | `WinForms-NT: WINFORMS_NT_PLATFORM=X11, but System.Windows.Forms.X11.dll cannot start here: cannot open the X display ':97'.` |
| Asked for by the switch | `WinForms-NT: the AppContext switch System.Windows.Forms.Platform is 'Sdl', but ...` |
| Not a platform | `WinForms-NT: WINFORMS_NT_PLATFORM=gtk is not a platform: use Headless, Win32 (Windows), Mac (MacOS), X11, Sdl, Android, iOS, Browser, Wayland or Remote, or the assembly-qualified type of a backend.` |
| A display, no backend starts | `WinForms-NT: no backend can show windows here. Tried: X11: cannot open the X display ':97'; Sdl: SDL cannot start its video here: No available video device. Check the display (DISPLAY, WAYLAND_DISPLAY) and the native libraries the backends need, or set WINFORMS_NT_PLATFORM=Headless to run without a display.` (when none is deployed: `... is not next to the application. Ship one of these DLLs with the application, or ...`) |

Desktop applications reference every desktop backend (the samples and the package do), so the same build runs
natively on Windows, macOS and Linux. Tests: `PlatformSelectionTests` (the variables, the system, the session and
the lookup are the selection's hooks, so the tests do not depend on the machine).

## Win32 backend

`System.Windows.Forms.Win32` (`Win32Platform`) is the native Windows backend. It builds on every OS (source-generated
`LibraryImport` and COM interop, blittable signatures, no Windows SDK) and only runs on Windows.

- **Windows.** One HWND per surface, always `WS_POPUP`: WinForms-NT paints the caption and borders. `WM_NCCALCSIZE`
  makes the whole window the client area (also maximized: the invisible border that Windows places outside the
  monitor is the managed chrome's margin). `WM_NCHITTEST` answers the managed hit test (`IPlatformWindowSink.HitTest`:
  `HTCAPTION`, `HTLEFT`..., `HTTRANSPARENT`, and `HTMAXBUTTON` for the maximize button: Windows 11 shows its snap
  layouts there; the button's non-client mouse messages are delivered to WinForms-NT as client ones). Forms with the
  managed chrome have `WS_CAPTION` (minimize/restore animations, caption double click, Aero Snap) and, when sizable,
  `WS_THICKFRAME | WS_MAXIMIZEBOX`; borderless forms have neither. `WS_CAPTION` also makes DWM animate their show and
  hide: `DWMWA_TRANSITIONS_FORCEDISABLED` turns that off while WinForms-NT plays a show animation or a close ghost of
  its own (docs/ANIMATIONS.md). Popups are `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE |
  WS_EX_TOPMOST` windows owned by their form (`WM_MOUSEACTIVATE` = `MA_NOACTIVATE`), tooltips are also
  `WS_EX_TRANSPARENT`; owned forms are owned windows; `ShowInTaskbar = false` is `WS_EX_TOOLWINDOW`. Window states go
  through `ShowWindow`; the bounds and state Windows reports (`WM_WINDOWPOSCHANGED`) go back to the sink.
- **The visible frame.** A form's bounds include the invisible resize margin of the managed chrome (7 logical units
  at the left, right and bottom, as Windows Forms on Windows 10 and 11), but the HWND of a form in the normal state
  only covers its visible frame: the surface is presented from the margin's offset, the device pixels the chrome
  leaves transparent (`NTFormChrome.GetInvisibleMarginDevice`, exact at 1.25, 1.5 and 1.75 where the right and bottom
  bands depend on the size by a pixel). Windows reports a layered window's whole rectangle as its frame
  (`DWMWA_EXTENDED_FRAME_BOUNDS`), whatever `WM_NCCALCSIZE` answers: with the margin in the HWND, the window captures
  of Snipping Tool, Alt+PrtScn or a capture at those bounds had it as padding (whatever was behind the window, white
  over a white page), and window sharing, Snap and the thumbnails get the same rectangle. The margin keeps resizing the
  window from just outside its border, as a native invisible border does: `Win32ResizeBorder` covers it with three
  windows (left, right, bottom) owned by the HWND (above it, hidden and destroyed with it), never activated, out of the
  taskbar and Alt+Tab, layered with a constant alpha of 1 (invisible, `WindowFromPoint` finds them); their
  `WM_NCHITTEST` is the form's hit test there (a chrome's resize border included) and a press is sent to the HWND as a
  press on its own border, so DefWindowProc runs the sizing loop of Windows on it. Sizes and positions, the minimum and maximum
  tracking sizes, the snapping of interactive sizes to the logical grid and `WM_GETDPISCALEDSIZE` go through the
  margin; client coordinates (mouse, drops, the IME, UI Automation, the WebView2 view, which asks the window for the
  offset with the registered message `WinFormsNT.SurfaceOffset`) are offset by it. A maximized window keeps the form's
  bounds: Windows places a maximized captioned window with its border outside the monitor whatever `WM_GETMINMAXINFO`
  and `WM_WINDOWPOSCHANGING` say, and that border is the form's maximized margin (8 logical units, the frame of Windows
  at every DPI).
- **Presenting.** The surface is copied (dirty rectangle only) into a 32bpp top-down DIB section the size of the
  window (the visible frame). Transparent surfaces (`PlatformWindowOptions.Transparent`: the margin and rounded corners
  of the chrome, regions, opacity) are layered windows updated with `UpdateLayeredWindowIndirect` (premultiplied alpha,
  `prcDirty`; the alpha of the transparent pixels of a sizable form, its rounded corners, is raised to 1 so that they
  still receive `WM_NCHITTEST`). Other windows are blitted with `BitBlt` (alpha forced to 255) and `WM_PAINT` blits the
  DIB again. A window that hosts a WebView2 view switches to `BitBlt` with a window region computed from the alpha
  of the part of the surface it shows (`AlphaRegion`): layered windows do not draw native children.
- **DPI.** The process is per-monitor DPI aware (v2, `SetProcessDpiAwarenessContext` when the platform is created;
  an application manifest declaring `PerMonitorV2` works too). `IPlatformWindow.Scale` is the window DPI / 96;
  `WM_DPICHANGED` resizes the window to the suggested rectangle (`WM_GETDPISCALEDSIZE` keeps the logical size), calls
  `OnScaleChanged` (which places the WebView2 views again at the new scale, pixel bounds and `RasterizationScale`) and
  paints and presents the new frame at once (`OnExposed`): the message arrives while the user drags the window to the
  other monitor, inside the modal move loop of Windows, where the idle paint does not run, and the window used to keep
  the old frame at its new size until the mouse was released. `Present` skips a surface painted at
  the old scale (`PixelConversion.MatchesScale`). Positions go through the same `ScreenLayout` as the SDL backend (the factor of a monitor is its
  DPI / 96), sizes and mouse coordinates through `DesktopScaling` (the rounding of the back buffer); interactive
  resizing snaps to that grid, so the surface always has the size of the window. `GetScreens` reports every monitor
  (`EnumDisplayMonitors`, `GetMonitorInfo`, `GetDpiForMonitor`) with its working area (`Win32Screens`).
  `WINFORMS_NT_SCALE` is not supported: the scale of a window is its DPI.
- **Input.** Mouse buttons with `CS_DBLCLKS` (the second press is a double click, as SDL reports), automatic capture
  while a button is down plus `SetMouseCapture`, `WM_MOUSEWHEEL`/`WM_MOUSEHWHEEL`, `TrackMouseEvent` for the leave.
  Keys are the virtual keys (`Keys` values) with the modifiers of the thread's key state; Alt and F10 never reach
  `DefWindowProc` (the menus are managed), Alt+F4 and Alt+Space do (close, system menu). `WM_CHAR` (control
  characters excluded: WinForms-NT makes them from the key down; surrogate pairs joined) is `OnTextInput`. IME:
  IMM32, the composition string is `OnTextComposition` (with the target clause as selection) and drawn by
  WinForms-NT, the result string `OnTextInput`; the candidate window is placed below the caret of
  `StartTextInput`. Touch and pen arrive as the mouse messages Windows synthesizes.
- **Event loop.** The UI thread runs the Win32 message loop: `ProcessEvents` waits with
  `MsgWaitForMultipleObjectsEx` until a message arrives or the next WinForms-NT timer is due, then dispatches every
  message of the thread (WebView2 and OLE included). `Wakeup` posts a message to a hidden helper window, which also
  receives `WM_SETTINGCHANGE`, `WM_DISPLAYCHANGE`, `TaskbarCreated` and the notification icon callbacks. Messages that
  Windows sends from inside a call of WinForms-NT (`SetWindowPos`, `ShowWindow`...) are delivered after the call, from
  `ProcessEvents`; exceptions raised in the window procedure are rethrown after `DispatchMessage`. During the modal
  loops of Windows (moving or resizing a window, a tray menu, an OLE drag) the windows keep painting, but the timers
  and invokes of the dispatcher wait.
- **OLE.** With an STA UI thread (`[STAThread]`): the clipboard is a COM `IDataObject` (`OleSetClipboard`, rendered on
  demand, flushed when the platform is disposed) with text, files (`CF_HDROP`), the image (PNG, `CF_DIBV5`, `CF_DIB`),
  HTML and RTF (`IPlatformClipboard.SetContent`, `GetFileDropList`, `GetHtml`, `GetRtf`); drag and drop uses
  `DoDragDrop` (`IPlatform.DragSource`) and a drop target per window (`RegisterDragDrop`) bridged to `NTDragDrop`
  (`IPlatformDropTarget`): files, text and images can be dragged in and out of the application, and drags inside
  the application keep their data object. Without OLE: the classic clipboard API and `WM_DROPFILES`.
- **Other services.** System cursors (`LoadCursor`) and custom cursors and window icons (`CreateIconIndirect`); the
  dark mode of the system (`AppsUseLightTheme`, `WM_SETTINGCHANGE` "ImmersiveColorSet" → `SystemColorMode`) and
  `DWMWA_USE_IMMERSIVE_DARK_MODE` on the windows; `DWMWA_WINDOW_CORNER_PREFERENCE` = `DWMWCP_DONOTROUND` and
  `DWMWA_BORDER_COLOR` = none (Windows 11): WinForms-NT draws the rounded corners and the border of the visible frame
  itself, while DWM would round and outline the HWND (a maximized window's includes the margin off screen) and does not
  round layered windows at all. No system backdrop (`DWMWA_SYSTEMBACKDROP_TYPE`, Mica): it needs a non-layered window
  with the frame extended into a client area painted transparent where the backdrop shows, while the surfaces are
  layered (per-pixel alpha for the margin and corners) and opaque; the windows11 themes paint the caption color DWM would
  show instead: the accent color with accent title bars, else Mica approximated from the wallpaper (`Win32SystemPalette`,
  theme colors `system:...`, docs/THEMES.md). No DWM shadow either (layered windows have none); the accent color (`Win32Platform.AccentColor`);
  `Shell_NotifyIcon` with native tray menus (`IPlatformNotifyIcons`; balloon tips stay the managed toast);
  `ShellExecuteEx` (`OpenUri`), `MessageBeep` (`Beep`); WebView2 through `System.Windows.Forms.WebView.Windows`,
  loaded by reflection like the SDL backend does, in the window's HWND.
- **Native handles.** `IPlatformWindow.NativeHandle` is the HWND (the SDL backend returns its HWND, NSWindow or X11
  window). Applications get it with the opt-in extension `NativeWindowHandles.GetNativeWindowHandle(control)`
  (namespace `System.Windows.Forms.Platform`): the handle of the control's top-level window. `Control.Handle` stays a
  managed identifier. The HWND of a sizable form in the normal state is its visible frame (`GetWindowRect` is the form's
  bounds without the invisible margin, see above).
- **Captures.** `Win32Platform.CaptureScreen`, `CaptureWindow` (`PrintWindow`: the visible frame) and `CaptureSurface`
  (the DIB, in the form's coordinates, the margin transparent) are used by tests and by `Gallery --smoke` in CI.

## macOS backend (AppKit)

`System.Windows.Forms.Mac` (net10.0, no macOS workload): AppKit through the Objective-C runtime binding of
`System.Windows.Forms.WebView.Mac` (`ObjC`: `objc_msgSend` function pointers with the exact signature of each call,
run-time classes). `NTPlatform` chooses it on macOS when it is deployed (the desktop samples reference it), then SDL3;
`WINFORMS_NT_PLATFORM=mac` or `sdl` forces one. `WINFORMS_NT_UNCONSTRAINED=1` lets a form be larger than the desktop
(`SystemInformation.MaxWindowTrackSize` is not enforced, on any backend; `WinFormsNTWindow` answers
`constrainFrameRect:toScreen:` with the frame asked): for screenshots of a fixed size on a small display
(docs/NORTHWIND-SHOTS.md).

- **Windows.** One borderless `NSWindow` per surface (`WinFormsNTWindow`, its own delegate). WinForms-NT draws the
  caption and the borders: a press on the caption starts `performWindowDragWithEvent:` (a double click zooms), a press
  on a border runs a resize loop (`MacGeometry.Resize`). Maximize fills the screen's `visibleFrame`; minimize uses the
  Dock. Popups and tooltips are at the pop-up menu level and never become key (the owner keeps the keyboard, as with
  `WS_EX_NOACTIVATE`).
- **Coordinates.** Logical units are points; `Scale` is the backing scale factor (2 on Retina displays). Screen
  positions flip around the primary screen (AppKit's origin is bottom-left), `MacGeometry`.
- **Presenting.** The content view (`WinFormsNTView`, layer-backed, not flipped) shows the surface as its layer's
  contents: the dirty rows are copied into a buffer laid out like a CoreGraphics image (premultiplied only for
  transparent windows) and a new `CGImage` replaces the contents without animation.
- **Input.** Mouse events of the view (a tracking area delivers moves and exits whether or not the window is key;
  Control-click is a right click), precise and line wheel deltas, keys by virtual key code (Command plays Control), and
  text through `NSTextInputClient` (`interpretKeyEvents:`): committed text, marked text for input methods, the caret
  rectangle for their candidate window. Files dropped from the Finder.
- **Loop.** `ProcessEvents` takes the events with `nextEventMatchingMask:untilDate:inMode:dequeue:` (which also runs the
  main run loop, so WebKit and timers work) and dispatches them with `sendEvent:`. `Wakeup` posts an
  application-defined event from any thread. An exception thrown by WinForms code called from AppKit is kept and thrown
  again after `sendEvent:` returns.
- **Application.** A regular application (Dock icon, menu bar with Hide and Quit) named after the entry assembly's
  product (outside an application bundle, `dotnet App.dll` would show "dotnet": the display name is set through
  LaunchServices, as Java's `-Xdock:name`). Quit asks the normal windows to close instead of terminating. The default
  theme is the macos family. The clipboard is `NSPasteboard` (text, PNG/TIFF, file URLs, HTML, RTF); cursors are
  `NSCursor`; `OpenUri` uses `NSWorkspace`; web views use the WKWebView host.
- **Notification icons** are status items of the menu bar (`MacNotifyIcons`): image, tooltip, a left click, and the
  `ContextMenuStrip` items as a native menu on a right click or Control-click.
- **Drag and drop.** The view is a drop destination for files, text, HTML, RTF and images, forwarded to
  `IPlatformDropTarget` (DragEnter/DragOver/DragDrop); `DoDragDrop` begins an AppKit dragging session from the mouse
  event being handled and runs the event loop until it ends, so other applications accept the drops.
- **Tests.** `MacBackendTests` (the pure conversions, every OS) and `tools/mac-smoke` (CI: `.github/workflows/mac.yml`),
  which drives a form with AppKit events on a macOS runner (clicks, typing, input method calls, move, resize,
  maximize, minimize, a popup, the clipboard, wakeup, the status item and its menu, a drop, the theme and the
  application name) and takes screenshots of Gallery and NorthwindDashboard. A drag to another application needs a
  real mouse and is not covered by CI.

## X11 backend

`System.Windows.Forms.X11` (`X11Platform`, net10.0) is the native backend of Linux and FreeBSD desktops on X11 (and of
Wayland desktops through XWayland). It is derived from the X11 backend of WPF-NT. libX11 and its extension libraries
(libXext for MIT-SHM and shapes, libXi, libXrandr, libXcursor, libXfixes) are loaded at run time through
source-generated `LibraryImport`s (LP64 structure layouts: 64-bit only), so the assembly loads where X11 is missing.
D-Bus (the tray, the desktop portal, AT-SPI2) is WinForms-NT's managed client (`src/Shared/Linux/DBus`): no libdbus-1.
`WINFORMS_NT_X11_TRACE=1` traces it.

- **Windows.** One top-level X window per surface, undecorated (`_MOTIF_WM_HINTS` with every function but no
  decoration): WinForms-NT draws the caption and the borders, like the other backends. ICCCM/EWMH: `_NET_WM_NAME` and
  `WM_NAME`, `WM_CLASS` (the entry assembly's name, not "dotnet"), `_NET_WM_PID`, `WM_CLIENT_MACHINE`,
  `WM_DELETE_WINDOW` (→ `OnCloseRequested`) and `_NET_WM_PING`, `WM_TRANSIENT_FOR` the owner (owned forms, modal
  dialogs, popups), `_NET_WM_WINDOW_TYPE` (normal, dialog for owned forms, popup menu, tooltip), size hints (the
  application's position, `USPosition`; minimum and maximum sizes; fixed size for non-sizable forms), `_NET_WM_STATE`
  (above for TopMost, skip taskbar, maximized, fullscreen, hidden), `_NET_WM_USER_TIME` (0 for windows shown without
  activation), `_NET_WM_ICON` from `Form.Icon`, `_NET_WM_WINDOW_OPACITY` for `Opacity`. Popups (menus, dropdowns) and
  tooltips are override-redirect windows that never take the focus (the owner keeps the keyboard, as with
  `WS_EX_NOACTIVATE`). Activation is `_NET_ACTIVE_WINDOW` (else `XSetInputFocus` once mapped); `FocusIn`/`FocusOut`
  are `OnActivated`.
- **Managed chrome.** A press on the caption reaches the form (a double click maximizes or restores it, the system menu
  opens on a right click); when the pointer then moves beyond the drag size the window manager moves the window
  (`_NET_WM_MOVERESIZE`, after giving up the implicit core and XInput 2 grabs of the press). A press on a border or a
  corner (the hit test of the chrome) resizes at once. Without a window manager (a bare X server, Xvfb) the backend moves
  and resizes the window itself under a pointer grab (`ResizedRectangle`, within the minimum and maximum sizes), and
  emulates maximize (the working area, the margin off screen), minimize (unmapped) and restore.
- **States.** Maximize, minimize and restore are `_NET_WM_STATE` requests and `XIconifyWindow`; the state the window
  manager applies (`_NET_WM_STATE`, `WM_STATE`) is reported with `OnWindowStateChanged`. A form without border (no
  alpha surface) maximized is fullscreen (`_NET_WM_STATE_FULLSCREEN`), as on Windows where it covers the task bar. A
  maximized sizable form keeps its invisible 8-unit resize margin off screen, as Windows does: the surface is that much
  larger than the window the window manager sized, it is put and its input taken at that offset.
- **Presenting.** The surface is copied (dirty rectangle only) into an MIT-SHM image (a System V segment attached by
  the server; `XShmPutImage` then `XSync`), or a client-side XImage put with `XPutImage` when the server is remote or
  refuses the segment (`WINFORMS_NT_X11_SHM=0` forces it). `Format32bppArgb` is the pixel layout of a 24/32-bit
  TrueColor visual. Windows have no background (no flash on expose or resize); `Expose` puts the frame again without
  repainting. Transparent surfaces (the rounded corners and resize margin of the chrome, `Opacity`, regions) get a
  32-bit ARGB visual (premultiplied pixels) when a compositing manager runs (`_NET_WM_CM_S<n>`); without one the window
  is cut to the opaque pixels with the shape extension (`ShapeRectangles`, YX-banded), so the corners show the desktop
  instead of black; the shape follows every change of the opaque part (a present that changes the alpha of a pixel
  marks it dirty: the frames of an opening animation, a new region). The resize margin is cut too, so the edges of the
  visible frame stand for it (`ShapedResizeProbe`): a press within 6 units of the left, right or bottom edge (4 under
  the caption's top edge; 16 units from a corner along an edge for the corner) is hit-tested at the point of the margin
  just outside, and resizes when the form answers a resize hit there (sizable forms in the normal state), with the
  resize cursor over these zones. Verified under Xvfb with and without openbox (tests/X11Interop/run.sh drags an edge).
- **Scale.** X11 window units are pixels; the scale is the desktop's: XSETTINGS `Gdk/WindowScalingFactor` (times the
  text scale of `Gdk/UnscaledDPI`, GNOME), else XSETTINGS `Xft/DPI`, else `Xft.dpi` of the resource database, in steps of
  1/4; `WINFORMS_NT_SCALE` overrides it, and `WINFORMS_NT_X11_SCREEN_SCALES=DP-1=2,HDMI-1=1` gives monitors their own
  scales (X11 has one scale per screen; per-monitor scales come from the user). Monitors are RandR 1.5 monitors (the
  whole screen without RandR) with the work area of `_NET_WORKAREA` cut to each; positions go through the same
  `ScreenLayout` as SDL3 and Win32, sizes through `DesktopScaling`. A move to a monitor with another scale, a RandR
  change, an `Xft.dpi` or XSETTINGS change at run time re-reads the layout and calls `OnScaleChanged` (the window keeps
  its logical size).
- **Input.** XInput 2.2 pointer events when the server has them (smooth scrolling from the scroll valuators, in
  fractions of a notch; wheel buttons emulated from them are dropped), core events otherwise; double clicks counted
  with the double-click time and distance of XSETTINGS; `XGrabPointer` for `SetMouseCapture`; leave events outside
  grabs. Keys: `XkbSetDetectableAutoRepeat` (repeats are presses without releases), the level-0 keysym of the key for
  the virtual key (layout-aware like Windows; the US position of the evdev keycode for non-Latin layouts; NumLock
  decides between the keypad digits and navigation), left and right modifiers folded into ShiftKey/ControlKey/Menu, the
  modifier state after the event (`X11Input`, pure, unit tested). Text input: XIM (`XMODIFIERS`: IBus, Fcitx, else
  Xlib's compose sequences) with on-the-spot preedit callbacks when the input method supports them
  (`OnTextComposition`, the reversed or highlighted clause as the selection), over-the-spot otherwise; the caret of
  `StartTextInput` is the spot of the candidate window; `CompleteComposition` commits and resets the context;
  `WINFORMS_NT_X11_IM_STYLE=onthespot|overthespot|root`.
- **Event loop.** `ProcessEvents` polls the X connection, an eventfd (`Wakeup`, from any thread) and the eventfds
  of the D-Bus sessions of the tray and of the desktop portal (`DBusSession`: the managed client reads its socket on a
  thread and queues the method calls and signals, which the UI thread dispatches and answers), with the timeout of the
  next timer; GTK (the web view) is pumped
  in 8 ms slices like with SDL3. The input method filters every event first (`XFilterEvent`).
- **Clipboard.** A thread with its own X connection and an input-only window owns and reads the selections, so that
  requests are answered while the UI thread is busy and the UI thread never waits for itself (`X11Selections`, derived
  from WPF-NT): CLIPBOARD with every format of `PlatformDataContent` in the MIME types of `SdlDataFormats` (shared with
  SDL3: text in the UTF-8 types and Latin-1 `STRING`, `text/html` without the CF_HTML header, RTF, PNG, other image types
  converted when read, `text/uri-list` and `x-special/gnome-copied-files`), each encoded when an application asks for
  it, `TARGETS`, `TIMESTAMP`, INCR transfers both ways for large data; `IsOwnedByApplication` follows SelectionClear.
  PRIMARY is read and owned by `X11Platform.GetPrimarySelectionText`/`SetPrimarySelectionText`, which implement the
  core's `IPlatformPrimarySelection`: the text boxes own PRIMARY and paste it with the middle button (see Text editing
  engines, PRIMARY selection).
- **Drag and drop.** XDND version 5 both ways (`X11DragDrop`): the protocol code of the SDL3 backend's XDND (`Xdnd`,
  pure), fed directly by the event loop: drops from other applications with DragEnter/DragOver feedback and every
  format, drags out with the effect of the target and the theme's dnd cursors, drags between the application's windows
  with the original data object.
- **Notification area** (`X11Tray`; the StatusNotifierItem and its D-Bus session are in `src/Shared/Linux/Session`, shared
  with the Wayland backend): a StatusNotifierItem (KDE, GNOME with the AppIndicator extension, Xfce, Cinnamon,
  MATE, LXQt, waybar...) on a session bus connection of its own with the icon pixmap, the tooltip, and the
  `ContextMenuStrip` items exported through `com.canonical.dbusmenu` (labels with mnemonics, separators, check marks,
  submenus, enabled state; the layout is updated when the menu changes); `Activate`, `SecondaryActivate` and
  `ContextMenu` are left, middle and right clicks. Without a StatusNotifierWatcher the icon docks in the XEmbed system
  tray (`_NET_SYSTEM_TRAY_S<n>`, shaped over the panel's background) and its menu is a `ContextMenuStrip`.
  `WINFORMS_NT_X11_TRAY=sni|xembed` forces one. (SDL3's tray on Linux shows a menu only.)
- **Settings.** Double-click time and distance, drag threshold and caret blink from XSETTINGS; dark mode from the
  `org.freedesktop.appearance color-scheme` of the XDG desktop portal (followed at run time) or the GTK theme name;
  `Application.NTOnSystemColorModeChanged` repaints when it switches. Cursors: the cursor theme through libXcursor (CSS
  names, then the X names), the core cursor font otherwise, custom cursors as ARGB Xcursor images at the device scale.
- **Web views.** `CreateWebView` loads the WebKitGTK host of `System.Windows.Forms.WebView.Linux` by reflection with the
  backend's display and window: the GTK window of the view is reparented under the X window, exactly as with SDL3 on
  X11 (`WINFORMSNT_WEBVIEW=WPE` uses WPE WebKit offscreen).
- **Accessibility.** The AT-SPI2 bridge of `src/Shared/Linux` (compiled into the Wayland, X11 and SDL3 backends), the
  X window being an `IAtSpiWindowHost`: extents in screen pixels from the window's position on the root window,
  activation from `FocusIn`/`FocusOut`, the caret from `SetTextEditing`.
- **Tests.** `X11BackendTests` (the pure parts, every OS), and under Xvfb in CI: `Gallery --smoke` (the screenshot is
  read back from the X server with `X11Platform.CaptureScreen`, also at scale 2), the WebBrowser and WebView2 demos,
  `tools/linux/atspi-smoke.sh` with `ATSPI_SMOKE_PLATFORM=x11`, and `tests/X11Interop/run.sh` (clipboard with xclip, XDND
  both ways with a GTK 3 application and between two WinForms-NT processes, the StatusNotifierItem against a test
  watcher). Checked by hand with xdotool under Xvfb and openbox: typing, menus, a modal dialog, wheel, moving, resizing,
  maximize/minimize/restore with and without a window manager, a live `Xft.dpi` change from 96 to 192, the XEmbed tray
  of stalonetray.

![Gallery on the X11 backend under Xvfb](images/gallery-x11.png)

![NorthwindDashboard on the X11 backend under Xvfb (maximized, scrolled with the wheel)](images/northwind-x11.png)

## Wayland backend

`System.Windows.Forms.Wayland` (`WaylandPlatform`, net10.0) is the native backend of Linux and FreeBSD desktops on
Wayland: the first candidate when `WAYLAND_DISPLAY` is set (see "Choosing the platform"). It is a plain Wayland client
written for WinForms-NT (phase 1). libwayland-client (1.20 or later), libwayland-cursor and libxkbcommon are loaded at
run time through source-generated `LibraryImport`s, so the assembly loads where Wayland is missing. There is no
wayland-scanner: requests are sent with `wl_proxy_marshal_array_flags` (no C varargs), every proxy gets one native
dispatcher (`wl_proxy_add_dispatcher`) that copies the event's arguments and queues it, and the managed handlers run
from the queue once libwayland returned (`WlConnection`), so a handler can throw, run a nested loop (a modal dialog
opened by a click) or destroy proxies. The core interfaces are the ones libwayland-client exports
(`wl_surface_interface`...); the extensions are described by hand in `WlProtocols` (`name:signature:types` per
message, in the order of the protocol XML). `WINFORMS_NT_WAYLAND_TRACE=1` traces it; `WAYLAND_DEBUG=1` shows the
protocol.

The constructor throws `PlatformNotSupportedException` (so that X11 or SDL3 is tried next) without `WAYLAND_DISPLAY`,
without libwayland-client or libxkbcommon, when the compositor cannot be reached or closes the connection, and when it
has no `wl_compositor`, `wl_shm` or `xdg_wm_base`.

- **Windows.** One `wl_surface` per surface. Forms are `xdg_toplevel`s: title, app id (the entry assembly's name, for
  the desktop entry and its icon), `set_parent` for owned forms, minimum and maximum sizes (the window geometry's), and
  client-side decorations asked through `zxdg_decoration_manager_v1` when the compositor has it: WinForms-NT draws the
  caption and the borders, as on the other backends. `NativeHandle` is the `wl_surface` pointer. The window geometry (`xdg_surface.set_window_geometry`) leaves out
  the invisible resize margin of the managed chrome (`NTFormChrome.GetInvisibleMargin` of the form), so that the
  compositor places, snaps, tiles and maximizes the visible frame; configured sizes are the geometry's plus that margin.
  Sizes the window committed itself and that the compositor echoes back late are not taken again (sway answers each new
  geometry with a configure of that size, which otherwise starts a ping-pong).
- **Managed chrome.** A press on the caption reaches the form (a double click maximizes or restores it); when the
  pointer then moves beyond the drag size the compositor moves the window (`xdg_toplevel.move` with the press's
  serial). A press on a border or a corner of a sizable form in the normal state starts `xdg_toplevel.resize` with
  its edges. Compositors that route input only inside the window geometry (sway) leave the margin without input: there
  the 1-unit visible border resizes.
- **States.** Maximize is `set_maximized` (a borderless form: `set_fullscreen`, as on X11), restore `unset_maximized`
  and `unset_fullscreen`; the state the compositor applies comes with the configure (`maximized`, `fullscreen`;
  `activated` is `OnActivated`). A state asked for and not granted (sway has no maximized floating windows) is reported
  back, so that the form follows the compositor. Minimize is `set_minimized`: xdg-shell never says whether a window is
  minimized, so it is reported at once, and the window is normal again when the compositor activates it; clients
  cannot unminimize (restoring asks for an activation). `Activate` asks for an `xdg_activation_v1` token with the serial
  of the latest input; compositors may refuse it (focus stealing prevention). `TopMost` is kept but has no effect (see
  TopMost below); `ShowInTaskbar` neither.
- **Popups.** Menus, dropdowns and tooltips are `xdg_popup`s of their owner (else of the window with the keyboard).
  Wayland has no global coordinates: the popup is placed by its offset from its parent, the difference of the bounds
  WinForms-NT gave both, measured from the parent's window geometry (an anchor rectangle of one unit inside the parent
  plus `set_offset` for the rest, gravity bottom-right, slide constraint adjustment: WinForms-NT already chose the side,
  so the compositor only slides the popup back on the output). Popups never take the keyboard (no `grab`: the form keeps
  it, as with `WS_EX_NOACTIVATE`), tooltips take no input at all (an empty input region). A popup moved while shown is
  repositioned (`xdg_popup.reposition`, xdg_wm_base 3), or mapped again on older compositors. Child popups are unmapped
  before their parent, as xdg-shell requires.
- **Positions.** `Bounds` keeps the position WinForms-NT gave a window (Wayland never tells clients where their windows
  are); only sizes come back from the compositor. `GetCursorPosition` is the pointer in the window under it offset by
  that window's bounds: consistent within the application, not the desktop's.
- **Presenting.** The surface is copied (the dirty rectangle) into `wl_shm` buffers in memfds: `XRGB8888`, or
  `ARGB8888` with premultiplied pixels for transparent surfaces (the rounded corners and the margin of the chrome) and
  `Opacity` (premultiplied into the pixels: the compositor shows the alpha). A buffer the compositor still holds is
  never written; the window keeps up to four, each with the area that changed since it was last drawn
  (`WaylandBuffer.Stale`), copied again before reuse. Each commit asks for a frame callback; presents that come before
  it are drawn into the same pending buffer and committed together when it fires (configures commit at once), so the
  window paints at the compositor's pace and not at all while hidden. Damage is `wl_surface.damage_buffer`.
- **Scale.** Wayland surface coordinates are logical units, the same as WinForms-NT's: input, sizes and popups need no
  conversion. `Scale` is the buffer scale: the compositor's preferred scale through `wp_fractional_scale_v1` (in 120ths)
  when it has it with `wp_viewporter`, the buffer then being the logical size times the scale (rounded up) and the
  viewport giving it the logical size; otherwise the preferred integer buffer scale (`wl_surface` 6) or the largest
  integer scale of the outputs the surface entered, with `set_buffer_scale` (and a viewport when there is one).
  `WINFORMS_NT_SCALE` forces it (rounded to an integer without a viewporter). A change calls `OnScaleChanged`; the
  surface keeps its logical size. Verified at 1, 1.5 (sway, fractional) and 2 (weston, integer).
- **Input.** The seat's pointer: enter, leave, motion, buttons (left, right, middle, side and extra as XButton1/2),
  double clicks counted with the double-click time, axis frames with `axis_value120` (high-resolution wheels) or
  `axis_discrete`, else continuous scrolling (touchpads: 10 surface units a notch) with the remainder kept. No explicit
  capture is needed: while a button is held the compositor sends the pointer's events to the surface it was pressed on.
  The keyboard: the XKB keymap the compositor sends (mapped from its fd) compiled by libxkbcommon, the state updated by
  the `modifiers` events, the key mapped with the keysym tables of the X11 backend (`X11Input`, compiled into this
  assembly: the level-0 keysym, the keypad's effective one, the US position for non-Latin layouts), the text of the key
  through the compose table of the locale (dead keys) or the key's UTF-8, key repeat from `repeat_info` with a timer of
  the event loop (`KeyboardDelay` and `KeyboardSpeed` in the metrics). Keys go to the window with the keyboard focus.
- **Input methods.** `zwp_text_input_v3` when the compositor has it: enabled while the window has the keyboard and a
  text editor of it has the focus (`SetTextEditing`), with the caret as the cursor rectangle; `preedit_string` is
  `OnTextComposition` (the byte offsets converted to characters), `commit_string` is `OnTextInput`, applied on `done`.
  `CompleteComposition` delivers the preedit and disables and enables the input method. `enable` is sent once per
  focus (it resets the input method's state: sent again on every caret move, as before, it could lose a composition);
  caret moves only send the cursor rectangle. Verified with Fcitx 5.1.7 and its pinyin engine on sway 1.9
  (input-method-v2): `n` `i` compose "ni", space commits 你 (`Compositor_InputMethodComposesAndCommits`, and by hand in
  a TextBox of AllControls). IBus 1.5.29 speaks only weston's input-method-v1, not wlroots' v2: not run.
- **Cursors.** `wp_cursor_shape_v1` when the compositor has it (the CSS shapes); otherwise the cursor theme
  (`XCURSOR_THEME`, `XCURSOR_SIZE`) through libwayland-cursor on a cursor surface at the window's scale (its built-in
  theme has the basic shapes where none is installed); custom cursors from their bitmap on that surface; hidden is a
  null cursor surface. Both paths verified on sway (`WINFORMS_NT_WAYLAND_CURSOR_SHAPE=0` forces the theme).
- **Clipboard.** The seat's `wl_data_device`, created at start (the compositor sends the selection when a window gets
  the keyboard). Reading: the selection offer's MIME types, and the chosen one received through a pipe (2 s at most);
  writing: a `wl_data_source` offering every format of `PlatformDataContent` in the MIME types of `SdlDataFormats`
  (shared with SDL3 and X11: text in the UTF-8 types and `STRING`, HTML, RTF, PNG and other images converted, file
  lists), each written on a thread pool thread when another client asks; `set_selection` uses the serial of the latest
  input. While the application owns the selection it answers from memory. Without a data device manager or a seat, an
  in-process clipboard.
- **PRIMARY selection** (`WaylandPrimarySelection`, `zwp_primary_selection_device_manager_v1`, which sway and weston
  offer): `IPlatformPrimarySelection`, as on X11 and SDL3 (the text boxes own the selection, the middle button pastes
  it; see Text editing engines). Text only, in the text MIME types of `SdlDataFormats`: a source that writes the text
  when another client asks, set with the serial of the latest input; the selection of another client read through a
  pipe. As with the clipboard, a client receives the selection when one of its windows gets the keyboard. Verified on
  sway between two connections, both ways (`Compositor_PrimarySelectionGoesBothWays`); `WINFORMS_NT_WAYLAND_PRIMARY=0`
  turns it off.
- **Screens.** `wl_output` (mode, integer scale, name, transform) and `zxdg_output_v1` (logical position and size, so
  fractional scales and the layout of several monitors); the working area is the whole output (Wayland does not say
  where panels are), the primary screen is the first output. The frame clock is paced by the fastest output's refresh
  rate.
- **Settings.** Dark mode and reduce motion from the XDG desktop portal (`org.freedesktop.appearance color-scheme`,
  GNOME's `enable-animations`), read at start and followed through `SettingChanged` on WinForms-NT's managed D-Bus
  client (`src/Shared/Linux/DBus`, as on X11); `Application.NTOnSystemColorModeChanged` repaints when it switches.
  Audio and video (GStreamer) and the MPRIS media controls are the shared Linux ones.
- **Accessibility.** The AT-SPI2 bridge of `src/Shared/Linux` in window coordinates (no screen positions on Wayland),
  as SDL3 does on Wayland. Verified with at-spi2-core 2.52 and libatspi on sway 1.9: `tools/linux/atspi-smoke.sh` with
  `ATSPI_SMOKE_PLATFORM=wayland` (225 checks: the tree, names, states, text, tables, actions such as pressing a button,
  focus events, extents in window coordinates, a restart of the accessibility bus). Not run with Orca.
- **Drag and drop** (`WaylandDragDrop`, the seat's `wl_data_device` version 3, both ways). Drops: the device's
  `enter`, `motion`, `leave` and `drop` events of a window are its `IPlatformDropTarget` calls. A drag of another client
  announces its formats (the MIME types of `SdlDataFormats`: text, URIs and files, HTML, RTF, PNG and other images) with
  empty values (`PlatformDataContent.IsPending`, as on Android and iOS): the data is read through pipes only when it is
  dropped, so a slow source never blocks the moves. The effect the control under the pointer accepts is the feedback
  (`wl_data_offer.accept` with a MIME type or none, `set_actions` with that action); the drop is finished (`finish`)
  with the action the compositor chose (copy or move: Wayland has no link). Drags (`IPlatformDragSource`): a
  `wl_data_source` offering every format of the data and the allowed actions, `start_drag` from the window under the
  pointer with the serial of the button press, and the event loop runs
  until the source is finished or cancelled; each format is written on a thread pool thread when the target asks. The
  effect is the action at the drop (`dnd_drop_performed`, then `dnd_finished`; wlroots also sends `cancelled` after
  `dnd_finished`, which is ignored), none when cancelled; Escape cancels. A drag between the application's own windows
  gives the drop targets the original data (never a pipe to the application's own UI thread). The release that ends a
  drag goes to the compositor's grab, not to the windows. `WINFORMS_NT_WAYLAND_DND=off` turns it off (the in-process
  drag loop of WinForms-NT then runs between the application's windows). Verified on sway: a drag of text from one
  connection to another (`Compositor_DragsTextToAnotherClient`: DragOver with the announced formats, the drop read
  from the source, Copy returned to the source), and the source's own window as a target on the way.
- **Notification area** (`WaylandTray`): the StatusNotifierItem of the X11 backend (`SniTrayIcon`, its dbusmenu menu
  and its `DBusSession` on WinForms-NT's managed D-Bus client), moved to `src/Shared/Linux/Session` and compiled into
  both backends behind `ISniTrayHost` (the poll sources, the deferred actions, the application's name of the backend;
  X11's behavior is unchanged, its XEmbed fallback stays in the X11 assembly). Wayland has no XEmbed tray: without a
  StatusNotifierWatcher on the session bus (KDE Plasma, GNOME with the AppIndicator extension, waybar...) the icon is
  inert. Verified against a private `dbus-daemon --session` with a watcher stub (registration, the Title property,
  Activate and ContextMenu as left and right clicks, a dbusmenu `clicked` event as the menu item's click).
- **Web views.** `CreateWebView` loads WPE WebKit 2.0 from `System.Windows.Forms.WebView.Linux` (rendered offscreen and
  painted by the control, as SDL3 does on Wayland: a Wayland surface cannot host GTK's X11 child window); its GLib main
  context runs as an event pump of the loop (8 ms slices). `WINFORMSNT_WEBVIEW=None` disables web views. Verified:
  `WebBrowserDemo --auto` passes on the Wayland backend under sway 1.9 with WPE WebKit 2.48.3 and WPEBackend-fdo 1.16
  (Debian's packages with their GStreamer 1.26 and GLib 2.84 in a private `LD_LIBRARY_PATH` on Ubuntu 24.04, whose own
  archive has no WPE): page to host and host to page calls, navigation, POST bodies and headers, offscreen input.
- **Window icons and the bell.** `SetIcon` uses `xdg-toplevel-icon-v1` when the compositor has it: square ARGB buffers
  at the sizes the compositor asks for (else 32 and 48) and the icon's own, applied with the next commit; otherwise the
  compositor shows the icon of the desktop entry of the app id (the entry assembly's name), as for every Wayland client.
  `Beep` rings `xdg-system-bell-v1` (the user's bell: a sound or a visual bell) for the window with the keyboard;
  without the protocol nothing happens, as in GTK 4 on Wayland (the terminal bell does not reach a desktop
  application, and playing a sound theme file would ignore the user's bell settings). None of the compositors of the
  tests has these protocols (sway 1.9, weston 13, mutter 46.2, KWin 5.27; they come with wlroots 0.19, mutter 47 and
  KWin 6, whose builds need a newer libinput, libwacom and libxml2 than Ubuntu 24.04 has): compile-checked, the icon
  sizes unit-tested.
- **Touch screens** (`wl_touch`, `WaylandTouch`): the first finger, with the browser backend's touch logic (shared
  behavior with Android and iOS): a drag on something that scrolls (`NTTopLevelWindow.GetTouchPanTarget`) pans it
  through `TouchPan` and a lift while moving flings it (`NTFling`, stepped by the loop's timer); a tap there is a click
  (the press held back until the lift), a second tap a double click; holding still then moving is a mouse drag, holding
  still and lifting on a control with a context menu a right click; elsewhere (buttons, thumbs, the caption and borders,
  which move and resize the window with the touch serial) the finger is the left button at once. `cancel` cancels the
  mouse press. `PrefersOverlayScrollBars` is true on a touch-only seat (no pointer), as on the touch backends. Verified
  through the real seat on KWin 5.27 with its fake input (`Compositor_DeliversTouchFromTheSeat`: the touch capability
  added, down, motion and up as the left button), and on headless forms for the pans, flings and taps
  (`WaylandTouchTests`). mutter 46.2's RemoteDesktop devices appear on the seat but their events did not reach clients
  headless; wlroots has no virtual touch device. A touch device going away (wl_touch released with the pointer's
  opcode) aborted the client: fixed.
- **TopMost.** Neither the core protocol nor xdg-shell lets a client keep a window above the others, and no protocol
  for it exists that sway or weston offer (KDE's and wlroots' layer shells are for panels and backgrounds, not
  application windows): `TopMost` is kept and has no effect. Owned forms (dialogs, tool windows) get
  `xdg_toplevel.set_parent` with their owner, which compositors such as mutter and KWin keep above it; sway does not.
  The request is sent (checked in the protocol traces on mutter 46.2 and KWin 5.27); the stacking it causes was not
  observed (neither compositor can read the screen back here).
- **Drag icons** (`WaylandDragDrop.DragIcon`): the drag's image on an icon surface given to `start_drag`, under the
  compositor's drag cursor: the image passed to `DoDragDrop`, else a snapshot of the source control (what the Android
  drag shadow and the iOS drag preview show; the X11 and SDL3 backends show the dnd cursors only), at most 192 units,
  at three quarters of its opacity, drawn at the scale of the source window (a viewport gives it its logical size, else
  an integer buffer scale), placed with `wl_surface.offset` so that the point of the source where the drag started is
  under the pointer, without input. Verified on sway: the image read back with wlr-screencopy under the pointer during
  the drag between two connections.
- **Screen capture** (`WaylandScreenCapture`, `IPlatformScreenCapture`: the `screen` source of the MCP's screenshots and
  of the scripts), with the first way the session offers: `ext-image-copy-capture-v1` with
  `ext-output-image-capture-source-v1` (wlroots 0.18 and later, KWin), `wlr-screencopy-unstable-v1` (wlroots before it,
  such as sway 1.9), then the XDG desktop portal's non-interactive `Screenshot` over D-Bus (GNOME, KDE, any session with
  a portal backend: the file the portal saves is read and deleted). Wayland does not tell where the windows are, so the
  picture is the whole output that the application's windows are on (the one most of them entered), at its pixel size.
  Verified on sway 1.9: wlr-screencopy (`Compositor_CapturesTheScreen`, and `winforms-nt mcp screenshot --source screen`
  on AllControls), and the portal (xdg-desktop-portal 1.18 with xdg-desktop-portal-wlr and PipeWire on a private session
  bus, `WINFORMS_NT_WAYLAND_CAPTURE=portal`). Weston 13 has neither protocol (its `weston_capture_v1` is for its own
  tools and needs `--debug`) nor a portal here: no capture. ext-image-copy-capture is compile-checked only (sway 1.9
  does not have it). `WINFORMS_NT_WAYLAND_CAPTURE=portal|none` forces the portal or turns the capture off.
- **Drawing tablets** (`WaylandTabletTool`, `zwp_tablet_manager_v2`): each tool (pen, eraser, airbrush) is the mouse, as
  Windows Forms gets a pen too: proximity in and out enter and leave a window, motion moves, the tip is the left button
  (the chrome moves and resizes the window), the barrel buttons are the middle (`BTN_STYLUS`) and right (`BTN_STYLUS2`)
  buttons, as GTK maps them; double taps count as double clicks. WinForms-NT has no pen input (no pressure, tilt or
  eraser in its controls or events, and no other backend reports them), so pressure, tilt, distance, rotation, sliders,
  wheels and the pads' buttons, rings and strips are ignored. No compositor of the tests has a virtual tablet: the
  tool's event path is unit-tested (`Tablet_ToolsDriveTheMouse`); the tablet seat is bound on sway without errors.
- **Not done yet:** a picture of a part of the screen (Wayland has no window positions), pen pressure.
- **Compositors and versions** (phase 4, all on Ubuntu 24.04, headless; the compositor tests of
  `WaylandBackendTests` are run against each with `WINFORMS_NT_TEST_WAYLAND_DISPLAY`):
  - sway 1.9 (wlroots 0.17): all pass, with wlroots' virtual pointer and keyboard and wlr-screencopy; a second output
    at scale 2 (`create_output`) for `Compositor_FollowsTheScaleOfEachOutput` (screens, a window moved across and back,
    a popup at the new scale); activation with `focus_on_window_activation focus` (sway's default marks the window
    urgent instead).
  - KWin 5.27.11 (`kwin_wayland --virtual`, `KWIN_WAYLAND_NO_PERMISSION_CHECKS=1` so that the tests may use its fake
    input): all pass, input, clipboard, PRIMARY selection, drag and drop, touch and activation through
    `org_kde_kwin_fake_input`; client-side decorations acknowledged (`zxdg_toplevel_decoration_v1.configure(1)`);
    restoring a maximized window takes the size KWin sends back, a size committed before (it was taken for a late echo
    of sway's and ignored: fixed). No screen capture protocol there.
  - mutter 46.2 (`mutter --headless --wayland --virtual-monitor 1280x800`): the tests without input pass (windows,
    popups, maximize and restore, presents); no decoration protocol (client-side by default), no cursor-shape (the
    libwayland-cursor theme), it maximizes a window larger than the work area itself. Input could not be injected.
  - weston 13: the tests without input pass (no seat headless).
  - Also verified: the portal's dark mode and reduce motion (xdg-desktop-portal 1.18.4 with xdg-desktop-portal-gtk
    1.15.1 on a private session bus, `Compositor_FollowsThePortalsColorSchemeAndAnimations`: read at start and followed
    through SettingChanged); tablets have no injector in any of them (unit-tested only).
- **Tests.** `WaylandBackendTests`: the pure parts on every OS (the selection falling back to X11 when the compositor
  cannot be reached, the protocol descriptions, keys from xkb keysyms and from a US keymap compiled by libxkbcommon,
  scales, popup offsets, resize edges, cursors, outputs, premultiplication); with a compositor named by
  `WINFORMS_NT_TEST_WAYLAND_DISPLAY` (skipped otherwise): a window presented and read back from the screen with
  wlr-screencopy (a partial present included), a popup moved while shown, maximize and restore (or the refusal),
  pointer input (move, click, double click, wheel) and keyboard input (text, Shift, repeat, Backspace) through wlroots'
  virtual pointer and keyboard (or KWin's fake input), the clipboard from one connection to another, a drag and drop
  between two connections
  (the target on a thread of its own, with its drag image read back), the PRIMARY selection both ways, the screen read
  back, the tray icon inert without a watcher; and without a compositor, tablet tools and the tray on a
  private `dbus-daemon --session` and touch on headless forms (`WaylandTouchTests`). Run them against a headless sway
  (pixman renderer, floating windows) or weston:

  ```
  mkdir -m 700 -p /tmp/wl && export XDG_RUNTIME_DIR=/tmp/wl
  printf 'output HEADLESS-1 resolution 1280x800\nfor_window [app_id=".*"] floating enable\n' > /tmp/wl/sway.conf
  WLR_BACKENDS=headless WLR_RENDERER=pixman WLR_LIBINPUT_NO_DEVICES=1 sway -c /tmp/wl/sway.conf &
  WINFORMS_NT_TEST_WAYLAND_DISPLAY=wayland-1 dotnet test tests/System.Windows.Forms.Tests --filter WaylandBackendTests
  weston --backend=headless --socket=wayland-test --idle-time=0 &   # no seat: the input tests are skipped
  ```

  Checked by hand on sway with a virtual pointer and keyboard: AllControls chosen by default with `WAYLAND_DISPLAY`
  (the MCP's `app-info` says `Wayland`), typing in a text box, menus and the theme dropdown (hover, click), a modal
  message box, moving by the caption, resizing by the border, a double click on the caption (refused by sway, the form
  stays normal), the dark theme, scale 1.5; weston with `--scale=2`.

![AllControls on the Wayland backend under a headless sway (the File menu is an xdg_popup)](images/allcontrols-wayland.png)

## Android

`System.Windows.Forms.Android` (net10.0-android): an app derives an activity from `WinFormsActivity` and returns its
main form from `CreateMainForm()`. Debug builds run the JIT, not the Mono interpreter the Android SDK picks for Debug (the
samples and the package set `UseInterpreter=false`; docs/MOBILE-NATIVE.md, "Debug builds"). Windows Forms runs on its own UI thread (so modal loops block it and not the Android
main thread); the main thread draws the window bitmaps in one `WinFormsView`, delivers touch, keys and IME input
(`WinFormsInputConnection`: committed text → `OnTextInput`, composing text → `OnTextComposition`, deletions → Backspace)
and handles the lifecycle. Forms and dialogs fill the screen above the soft keyboard; popups keep their bounds. Touch:
a tap is a click (the release is delayed 90 ms so the pressed state shows), a drag on the pan target scrolls with a
fling, holding still 450 ms starts a mouse drag (cards, splitters) or, on a control with a context menu, is a right click
when the finger lifts, two fingers pinch as Ctrl+wheel. Back closes the open popup, then the top form; rotation, split
screen, density and dark mode changes need no restart; timers stop while paused; the clipboard is the system one for
text; `IPlatform.OpenUri` opens URLs with intents (`Help.ShowHelp`). The activity is edge to edge: the view goes under the
status bar (`WindowInsets` and the display cutout reach `WinFormsView.OnApplyWindowInsets`) and full-screen forms
fill the safe area (`Screen.WorkingArea`), updated on rotation, status bar visibility and keyboard. The native device
features (next section) are `AndroidDevice`: activity and permission results come back through `WinFormsActivity`
(`OnActivityResult`, `OnRequestPermissionsResult`), deep links and notification taps through its intents (`OnCreate`,
`OnNewIntent`), files are shared with `WinFormsFileProvider` (a content provider declared by the package), and the
input connection takes the input type, IME action and autofill hint of the focused editor.

- **Presenting.** `AndroidWindow.Present` (WinForms UI thread) converts the dirty rectangle of the back buffer to the
  memory layout of an ARGB_8888 bitmap (R, G, B, A bytes, premultiplied); the main thread copies those rows straight into
  the Android bitmap (`AndroidBitmap_lockPixels`, libjnigraphics) and invalidates the view. `Bitmap.setPixels` copied each
  frame through two Java arrays.
- **Drag and drop** (`AndroidPlatform.DragDrop.cs`; with other apps in split screen, multi-window, freeform windows on
  tablets, ChromeOS and DeX, and inside the app). The formats shared by both mobile backends are in the core
  (`MobileDragData`: MIME types and uniform type identifiers, the pending content, conversions, effects; unit tested in
  `MobileDragDropTests`).
  - Drop target: an `OnDragListener` on the `WinFormsView` (main thread) queues the drag to the UI thread, where the
    window under the finger gets `IPlatformDropTarget.OnDragOver`/`OnDragLeave`/`OnDragDrop`. Android gives the data of
    another app's drag only with `ACTION_DROP`: until then the targets see the formats of its `ClipDescription` as a
    pending content (`PlatformDataContent.IsPending`: the formats are present with empty values, so `DragEnter` can
    check `GetDataPresent`), then `DragDrop` gets the data (`NTDragDrop` makes the data object again). On the drop the
    activity asks for the drag and drop permissions of the other app's URIs, the main thread waits (at most 4 s,
    Android waits 5 s) for the UI thread to decide with the target under the finger and reports that to the source;
    the UI thread then reads the items: text, `htmlText` (in the CF_HTML format of `DataFormats.Html`), `content://`
    URIs copied through the `ContentResolver` into files of the cache folder (named by their display name), `file://`
    URIs as files, other links as text; the first image is also the PNG `Bitmap`. Another app's drag allows a copy
    (Android only tells the source whether the drop was accepted).
  - Drag source (`IPlatform.DragSource`): `DoDragDrop` (UI thread, from a mouse move with the finger down: the touch
    layer turns a held finger into a mouse drag, or presses at once outside scrolling areas) starts
    `View.startDragAndDrop` with `DRAG_FLAG_GLOBAL` on the main thread: a `ClipData` with the text and HTML, the image
    and the files as content URIs of `WinFormsFileProvider` (`DRAG_FLAG_GLOBAL_URI_READ`), and a drag shadow (the
    image given to `DoDragDrop`, else a snapshot of the source control, `NTDragDrop.CreatePlatformDragImage`). It then
    runs the UI thread's events until `ACTION_DRAG_ENDED`: the app's own windows are drop targets with the original
    data object (the drag's local state marks it), touches are not delivered meanwhile (the finger belongs to the
    drag), and the result is the effect of the app's own target or, for another app, a copy when it accepted the drop.
  - Verified on the API 28 emulator: drags inside the app through Android's drag (shadow, `DragEnter` feedback,
    `DoDragDrop` returning `Copy`), a drag of text into another app in split screen (`am start --windowingMode 3`;
    the Contacts editor received it) and drops of another app simulated through the listener's path
    (`AndroidPlatform.SimulateDrop`: text, HTML and a content URI read through the `ContentResolver`, Gallery's
    `winformsnt://gallery/dragdrop?simulate=1`). A real drop from another app (its `DragEvent`, the permission request)
    was not driven on the emulator. Gallery: the Drag and drop page.

  ![A drag from WinForms-NT into the Contacts app in split screen (Android API 28 emulator)](images/android-dragdrop-split.png)

- **Build.** The samples compile every assembly ahead of time with LLVM in Release (`RunAOTCompilation`,
  `AndroidEnableProfiledAot=false`, `EnableLLVM`); AOT needs trimming, so `TrimMode=partial` (only the framework assemblies
  marked trimmable). The default build precompiles a startup profile only and JIT-compiles the drawing engine, which
  Mono runs much slower. `Directory.Build.targets` adds `System.Formats.Nrbf` to Android and iOS apps:
  `System.Private.Windows.Core` (from System.Drawing.Common) references it, their runtime packs lack it, and the Mono AOT
  compiler fails on that assembly without it. Debug builds stay JIT and are much slower than Release.

## iOS

`System.Windows.Forms.iOS` (net10.0-ios, iOS/iPadOS 15+): an app derives its application delegate from
`WinFormsApplicationDelegate` (registered as `AppDelegate`, started by `UIApplication.Main`) and returns its main form from
`CreateMainForm()`; `OnInitializeApplication()` runs first (theme, color mode, culture). The model is Android's: one
`UIWindow` whose root `WinFormsViewController` shows one `WinFormsView`; forms and dialogs fill the safe area, popups keep
their bounds. Logical units are UIKit points; `Scale` is the screen scale.

- **Threading.** Windows Forms runs on the main thread (UIKit objects may only be used there). After launch a run loop
  timer (not a dispatch block, so that nested loops still drain the main dispatch queue) starts the WinForms message
  loop, which never returns: `IOSPlatform.ProcessEvents` flushes the presented windows to their layers, then runs the main
  run loop with `CFRunLoopRunInMode(default, timeout, returnAfterSourceHandled)` (like SDL on iOS) and delivers the queued
  UIKit events. Modal loops (`ShowDialog`, `MessageBox`, the native file dialogs) therefore keep touches, the keyboard,
  animations and system sheets alive. `Wakeup` dispatches an empty block to the main queue. UIKit callbacks (touches,
  keys, keyboard frames, lifecycle) are queued, never run WinForms code directly; the main thread gets a
  `WindowsFormsSynchronizationContext` so that `await` continues in the WinForms queue.
- **Rendering.** Each top-level window is a `CALayer` (sublayer of the view's layer, in z-order, without implicit
  animations) whose contents are a `CGImage` of the back buffer at the screen scale. `Present` copies the dirty
  rectangle into a shadow buffer; once per loop turn the shadow buffer is copied into a pooled block that becomes the new
  image (32-bit BGRA, the SDM pixel format, no conversion). A layer below the windows paints the status bar strip.
  `IOSPlatform.CaptureScreen()` renders the view to a PNG (used by the samples' smoke mode).
- **Input.** Touches use the Android model (`IOSPlatform.Touch.cs`): a tap is a click (released 90 ms later), a drag on
  the pan target scrolls with a fling, a 450 ms long press starts a drag or opens the context menu, two fingers pinch
  as Ctrl+wheel; timers are `NSTimer`s, the fling is driven by a `CADisplayLink`. The left edge swipe is Back (closes the open popup, then the top dialog; the main
  form stays). Hardware keys (`pressesBegan`, `UIKey` HID usages) are key events; Command maps to Control.
- **Keyboard.** `WinFormsView` implements `UITextInput` and becomes first responder while a text editor has the focus
  (after a tap, like Android). The document the keyboard edits is `IOSTextInput`, a mirror of the focused WinForms text
  editor (`TextBoxBase`, the edit field of a `ComboBox`): its text, selection and composition. UIKit reads and edits the
  mirror synchronously (it asks for the selection right after an edit); each edit is also queued to the control with
  the contract of the Android backend: committed text is `OnTextInput`, marked text (`setMarkedText:selectedRange:`, the
  composition of the Japanese, Chinese and Korean input methods and of the word being typed) is `OnTextComposition`
  with its cursor and target clause (drawn underlined at the caret, the target clause with a thick underline;
  `unmarkText` commits it, an empty marked text cancels it), delete is Backspace, `replaceRange:withText:`
  (auto-correction, spelling suggestions, dictation, text replacements) selects the range in the control and types the
  text, then puts the caret back; return is Enter, Tab for `ReturnKey = Next`, Done also hides the keyboard. The
  control applies the edits with its own rules (max length, casing, masks, undo); once the queue is drained (and on
  every repaint) the mirror is compared with the control again and a difference (a change by the program, a
  character refused, a tap that moved the caret, another control focused) is reported to the keyboard through its
  input delegate (`textWillChange`/`selectionDidChange`...). The geometry comes from the control's text layout:
  `caretRectForPosition`, `firstRectForRange` (the candidate bar), `selectionRectsForRange`,
  `closestPositionToPoint` (the space bar trackpad and the loupe), lines for up/down; `UITextInputStringTokenizer`
  gives words and sentences. A password box shows its mask characters to the keyboard. `IOSPlatform.PreferredKeyboardLanguage`
  (the responder's `textInputMode`) shows a given keyboard (Japanese, Chinese...) when the user enabled it. A long
  press in a text box without a `ContextMenuStrip` selects with the finger, then shows the system edit menu
  (`UIEditMenuInteraction` on iOS 16+, `UIMenuController` on iOS 15) with the actions that apply (`cut:`, `copy:`,
  `paste:`, `select:`, `selectAll:` of the view, run on the focused text box). The `UITextInputTraits` follow `PlatformTextInputOptions` (keyboard type, return key type,
  secure entry, auto-correction, capitalization, `textContentType` for autofill hints, dark keyboard in dark mode) and
  are reloaded when another editor gets the focus. The keyboard frame (`UIKeyboardWillChangeFrame`) shrinks the
  working area; the focused control is scrolled into view.
- **Safe area, rotation, lifecycle.** `View.SafeAreaInsets` (status bar, sensor housing, home indicator) and the keyboard
  give `Screen.WorkingArea` (`NTSafeArea`), refreshed on every layout (rotation, split view, status bar visibility).
  `traitCollectionDidChange` follows dark mode (`Application.NTOnSystemColorModeChanged`) and scale changes; in the
  background timers stop; memory warnings collect. `UIPasteboard` is the clipboard (text and PNG).
- **Drag and drop** (`IOSPlatform.DragDrop.cs`; with other apps on iPad in split view, slide over and Stage Manager,
  and inside the app on iPhone too, iOS 15+). Same core as Android (`MobileDragData`).
  - Drop target: a `UIDropInteraction` on the view. Session updates call `IPlatformDropTarget.OnDragOver` of the window
    under the finger (synchronously, like the macOS backend: the proposal must be returned) and propose the effect the
    control chose (`UIDropOperation` copy or move; a link is a copy); another app's items announce their type
    identifiers only, so the targets see a pending content until the drop. On the drop the `NSItemProvider`s are
    loaded (`loadDataRepresentation`/`loadFileRepresentation`, on UIKit's threads, then posted to WinForms): text
    (UTF-8 or UTF-16), HTML (as CF_HTML), RTF, images (the first as the PNG `Bitmap`, every image also as a file),
    URLs as text, and files (any other type) copied into a folder of the temporary directory with their suggested
    names. Another app's drag allows a copy.
  - Drag source: UIKit starts a drag only from its own gesture (`UIDragInteraction`: a long press, then a move) and has
    no API to start one from code, while WinForms starts a drag from a mouse move (`DoDragDrop`). So the touch layer
    probes after its long press (450 ms, finger still, no context menu, not a text box, not a scroll bar, track bar or
    splitter): the pointer moves by the drag size (and back when nothing happens). When the control calls `DoDragDrop`
    then, the drag waits for UIKit's lift, which asks the drag interaction's delegate for its items a moment later:
    one `UIDragItem` with the text, HTML, RTF and PNG representations (richest first) and one per file
    (`IOSPlatform.CreateItemProviders`), with the preview of the drag image (or a small badge). The session carries
    them to other apps; the app's own windows get the original data object through the drop interaction (the
    session's local context marks it), and the operation the session ends with is the result. When UIKit does not
    lift the drag (the finger moved first, or the drag started from a quick move), the drag stays in the app: the
    touches drive the drop targets of the app's windows and the release drops, as with the desktop's drag loop.
  - The drag interaction is enabled on iPhone too (disabled by default there). Written and compile-checked against
    Microsoft.iOS 26.5 (the reference assembly); the smoke run (`DragDropSmoke`) checks in the simulator a drop of
    another app (text, an image and a PDF file in providers made by UIKit) through the drop interaction's path, the
    items this app gives other apps loaded back by a drop, and a drag inside the app driven by touches. UIKit's lift
    itself (the timing of the probe against the lift gesture) cannot be scripted in the simulator and was not run.
- **Device features.** `IOSDevice` (next section, docs/MOBILE-NATIVE.md): system view controllers are presented by the
  root view controller; a sheet swiped away, or dismissed by `IOSPlatform.DismissPresented()` (automation), completes
  as cancelled. Custom URL schemes arrive through `application:openURL:options:`; the notification center delegate is
  installed while the app finishes launching (local and push notifications, `IOSPushNotifications`); the APNs device
  token and data-only pushes arrive through `WinFormsApplicationDelegate`'s `RegisteredForRemoteNotifications`,
  `FailedToRegisterForRemoteNotifications` and `DidReceiveRemoteNotification`.
- **App setup.** One window scene (`WinFormsSceneDelegate`), which apps built with the iOS 27 SDK need: the
  package adds the scene manifest (`WinFormsNT.iOS.plist`) to an app that has none, `WinFormsNTSceneManifest=false`
  leaves it out, and an app without one runs on the application delegate life cycle. Info.plist needs `UILaunchScreen`
  (otherwise iOS runs the app in a compatibility size), the orientations, and the usage descriptions of the features
  used; the app projects set `MtouchLink=None` (WinForms uses reflection) and no `MtouchInterpreter` (full AOT, see
  AOT below). Push notifications also need the `aps-environment` entitlement (docs/MOBILE-NATIVE.md). The samples (`samples/Gallery.iOS`,
  `samples/NorthwindDashboard.iOS`) link the forms of the Android samples (including the Drag and drop page) and have a smoke mode (`--smoke`, or
  `SIMCTL_CHILD_WINFORMS_NT_SMOKE=1`) that CI runs in an iPhone and an iPad simulator (`.github/workflows/ios.yml`,
  `tools/ios/smoke.sh`).
- **AOT.** iOS forbids JIT, so managed code is compiled ahead of time (Mono AOT) or interpreted. The samples use **full
  AOT**: no `MtouchInterpreter`, every assembly (WinForms-NT, SDM, the framework, `aot-instances.dll` of the shared
  generic instances) is compiled, and the app has no interpreter (`RuntimeFeature.IsDynamicCodeSupported` is false;
  `IOSPlatform.CodeExecution` reports "AOT only"). The Mono AOT compiler of Microsoft.iOS 26.5 (AOT pack 10.0.12) used to
  crash (segmentation fault, exit code 139) on `System.Private.Windows.Core.dll` (from System.Drawing.Common, referenced
  by SDM) and on `aot-instances.dll`, so that assembly was interpreted (`MtouchInterpreter=-all,System.Private.Windows.Core`).
  The cause, found on Android: `System.Private.Windows.Core` references `System.Formats.Nrbf`, which the mobile runtime
  packs do not contain, and the compiler crashed instead of reporting the missing assembly. `Directory.Build.targets`
  adds the `System.Formats.Nrbf` package to the iOS and Android apps that reference SDM (an app outside this repository
  adds `<PackageReference Include="System.Formats.Nrbf" Version="10.0.0" />` itself). Verified by CI (iOS workflow runs
  35 and 39, `tools/ios/aot-probe.sh`): the simulator build compiles both assemblies (about 130 s, app 546 MB in Debug; AOT with
  the interpreter as a fallback, `MtouchInterpreter=-all`, 83 s), the iPhone and iPad smoke runs of both samples run
  with "AOT only" (no missing AOT code at run time), and the device builds (ios-arm64, Release, LLVM, not signed) of both
  samples compile, about 25 minutes each (apps of 244 and 245 MB). Time to the first frame in the CI simulator, warm starts measured
  from `xcrun simctl launch` (`tools/ios/startup.sh`): 2.3 to 2.6 s with full AOT against 2.5 to 3.5 s with the
  interpreter only. Not yet run: a device (signing), and code that needs dynamic code at run time (an app that emits
  or compiles expressions, or makes generic instances over value types by reflection, sets `MtouchInterpreter=-all` to
  keep the interpreter as a fallback).

## Browser (WebAssembly)

`System.Windows.Forms.Browser` (net10.0, for .NET's `browser-wasm` runtime): every top-level surface is a canvas in its
own element of a desktop element that fills the page; presents convert the dirty rectangle to RGBA in WebAssembly memory
and `putImageData` it; DOM input is queued in JavaScript and read by `ProcessEvents`. The loop blocks through JavaScript
Promise Integration: it runs inside a `WebAssembly.promising` call and its wait is an import wrapped with
`WebAssembly.Suspending`, so the modal loops work unchanged on the browser's one thread. See docs/WASM.md.

### Without nested loops (the asynchronous application model)

A platform reports `IPlatform.CanBlock` (`Application.CanBlock`): `false` when its own event loop drives the application
and must never be blocked (a browser without JSPI). The blocking entry points (`Application.Run`, `Form.ShowDialog`,
`MessageBox.Show`, `Application.DoEvents`, `DoDragDrop`, `Application.RunModalLoop` under them) throw
`PlatformNotSupportedException` there; their asynchronous counterparts work on every platform and are the same code
everywhere: `Application.RunAsync`, `DoEventsAsync`, `Form.ShowDialogAsync`, `MessageBox.ShowAsync`,
`CommonDialog.ShowDialogAsync`, `TaskDialog.ShowDialogAsync`, `Control.DoDragDropAsync`, `UITypeEditor.EditValueAsync`.
A modal dialog is `Form.NTBeginModal` (modal state, owner and other windows disabled, shown) and `Form.NTEndModal`;
`ShowDialog` runs `Application.RunModalLoop` between them, `ShowDialogAsync` registers its end condition with
`Application.NTBeginWait`, which `NTDispatcher.RunOnce` checks after each pass (`Application.NTAfterRunOnce`): waits end
in reverse order and never inside a blocking loop started after them. The message loop is `BeginMessageLoop` and
`EndMessageLoop` around a loop of passes (`Run`) or around the passes a platform makes itself (`RunAsync` where the
platform cannot block: `Application.NTPump`, called by the browser backend for each event, wakeup and timer). Library
code that has to work both ways is written once as an asynchronous method with a `nonBlocking` argument: with `false`
every call in it blocks and returns a completed task, so the method runs synchronously to its end (the property grid's
editors, the file dialog's prompts). `WINFORMS_NT_NO_BLOCKING=1` forces `CanBlock` off on any backend (tests). The table
of the asynchronous API and of what the library's own dialogs do is in docs/WASM.md ("Two modes").

## Remote (a server, shown in a browser)

`System.Windows.Forms.Remote` (`RemotePlatform`) runs the application on a server and shows it in a web browser: every
top-level surface is a canvas in a page served by the application itself or by `winforms-nt serve`; the platform's
calls go to the page as JSON over a WebSocket, the pixels as 64×64 tiles (solid or XOR-ed and deflated), and the DOM
input comes back as events delivered by `ProcessEvents`. The loop blocks as on a desktop, so modal dialogs work
unchanged. Selected by `WINFORMS_NT_PLATFORM=remote` only; the runner serves Windows builds with it too (its compat
directory has it). See docs/REMOTE.md.

## Device features (mobile)

Native features that only the operating system provides (pickers, sheets, permissions, location, notifications,
secure storage, deep links) are exposed by `System.Windows.Forms.Devices.Device` (`Devices/`), one module per area with
the names of Wisej.NET Hybrid (`Device.Permissions`, `Device.Media`, `Device.Sharing`, `Device.LocalNotification`...).
The modules are thin public classes over the optional `IPlatform.Device` capability (`IPlatformDevice`, one platform
interface per module, `null` when absent): a missing module reports `IsSupported = false` and throws
`PlatformNotSupportedException`, or uses a desktop fallback (Launcher: the shell; FileSystem: the standard folders;
Preferences: a JSON file; Permissions: `Unknown`; StatusBar: keeps its values; Email, PhoneDialer, Map: `mailto:`,
`tel:` and map web links opened by the shell; Authentication: `NotAvailable`). `Device.Valid` tells whether the
platform has native device features at all.

- **Batch 2 modules.** `Device.Contacts` (system picker), `Device.Authentication` (biometric prompt with a
  `BiometricResult`), `Device.BarcodeScanner`, `Device.Email`, `Device.Sms`, `Device.PhoneDialer`, `Device.Map`,
  `Device.Vibration`, `Device.HapticFeedback`. The links of the map apps, `mailto:` and iOS `sms:` are built in the core
  (`NTMapLinks`, `EmailMessage.ToMailtoLink`) so that they are unit-tested once.
- **Pluggable barcode decoder.** Platforms without a system barcode reader (Android without Google Play Services, the
  desktops) set `IPlatformBarcodeScanner.NeedsDecoder`: the platform only provides the camera (Android: a Camera2
  preview whose luminance frames go to the decoder, one at a time on the thread pool) and the application registers an
  `IBarcodeDecoder` (`Device.BarcodeScanner.Decoder`, for example an adapter over ZXing.Net). Pictures are decoded in
  the core with the decoder (`BarcodeLuminanceImage.FromBitmap`), so `DecodeImageAsync` also works on desktops; iOS reads
  codes with AVFoundation and Vision and needs no decoder. No decoder ships with WinForms-NT: a QR decoder that reads
  camera frames reliably (finder patterns, perspective, Reed-Solomon, the data modes, damaged and tilted codes) is a
  project of its own, and the 1D symbologies more so.

- **Threading.** Platform tasks complete on any thread (the Android main thread, the thread pool); `NTDeviceTasks.OnUIThread`
  completes the module's task through the dispatcher queue, so continuations run on the WinForms UI thread, and turns
  a cancellation into the default result (`null`, `false`, empty). `NTDeviceTasks.Wait` runs a modal loop
  (`Application.RunModalLoop`) for the synchronous variants and for the native file dialogs, which keep the synchronous
  `ShowDialog` contract.
- **Unsolicited events** (deep links, tapped notifications, push tokens and messages) come from the platform through
  `PlatformDeviceEvents` (callable from any thread, raised on the UI thread). A tapped notification that started the app
  is kept until the first `Responded` handler is attached (the same for `PushNotifications.NotificationTapped` and
  `MessageReceived`); push events reported before the platform is installed are delivered once it is.
- **Push notifications.** `Device.PushNotifications` takes its service from `IPlatformDevice.PushNotifications` (iOS:
  APNs through the application delegate and the notification center delegate) or from the application
  (`DevicePushNotifications.Provider`, an `IPushNotificationProvider`: on Android an FCM provider written by the app,
  since WinForms-NT does not bundle the Google services); the last token is kept in `Device.Preferences` so that
  `TokenChanged` means a new token. See docs/MOBILE-NATIVE.md (Push notifications).
- **Controls backed by native features.** `FileDialog`/`FolderBrowserDialog.RunDialog` use `IPlatformFilePicker` when
  the platform has one and `CommonDialog.UseNativeDialog` is set (the filter of `FilterIndex` becomes MIME types:
  `NTMimeTypes`); `DateTimePicker`'s drop-down uses `IPlatformDateTimePicker` (`NativePicker`); `NotifyIcon.ShowBalloonTip`
  posts a local notification; `Application.UserAppDataPath` and friends move into the app sandbox
  (`IPlatformFileSystem.AppDataDirectory`).
- **Keyboard options.** `NTTopLevelWindow.UpdateTextInputArea` computes `PlatformTextInputOptions` for the focused editor
  (`NTSoftKeyboard.For`: the `TextBoxBase.KeyboardType`/`ReturnKey`/`AutoCorrect`/`AutoCapitalize`/
  `AutofillHint` extension properties, else inferred from password characters, `NumericUpDown`, digit masks and
  autofill hints) and passes them with `IPlatformWindow.SetTextInputOptions` before `SetTextEditing`.
- **Safe area.** Mobile platforms report the screen minus the system bars, the display cutout and the keyboard as
  `Screen.WorkingArea` (`NTSafeArea`), and lay full-screen forms out in it.
- **Tests.** `HeadlessDevice` (set `HeadlessPlatform.Device`) has scriptable fakes for every module: handlers for the
  pickers and prompts (default: the user cancels), in-memory stores, and injected events (`OpenLink`,
  `TapNotification`, `HeadlessGeolocation.Move`).

The Android implementation is `AndroidDevice` and its modules, the iOS one `IOSDevice` (see the Android and iOS sections
and docs/MOBILE-NATIVE.md, which lists every module with its Android and iOS mechanisms, the app setup and what is left).


## Forms

The caption and borders are drawn by `NTFormChrome` with metrics from the theme (docs/THEMES.md, Window chrome
metrics): by default the Windows 10 metrics (a sizable 300x300 form has a 284x261 client area, as on Windows), in the
windows11 themes a 32 pixel title bar (284x260). Designer-generated forms set `ClientSize`, so their layouts are
unchanged; a theme switch keeps `ClientSize`. Like Windows, sizable forms have an invisible 7 pixel resize margin
(transparent surface pixels of a top-level form). The platform moves and resizes undecorated windows through
`IPlatformWindowSink.HitTest`.

**MDI children (Windows mode)** and other forms with `TopLevel = false` are drawn on the surface of their top-level
form: their margin is left unpainted (what is below them shows; clearing it to transparent punched holes through the
whole window down to the desktop), their caption and borders are dragged in process (`Form.NT.ChildChrome.cs`: move,
resize from the borders and the margin with the resize cursors, minimum/maximum sizes, the new bounds kept as restore
bounds), a press anywhere in an inactive child activates it and brings it to the front (WM_MOUSEACTIVATE), as does
`ActivateMdiChild`. A maximized child has its frame outside the MDI client (only its client area shows; its buttons are
merged into the menu strip), also when the container is resized (`MdiWindowsTests`). CI checks the MDI container
surface on Win32 (`Gallery --smoke-mdi`).

![MDI children in windows11-light (headless)](images/mdi-floating-windows11-light.png)

**Minimized MDI children** (`MDI/MdiClient.NT.Icons.cs`, `NTFormChrome.IsMinimizedMdiChild`). As
`DefMDIChildProc`/`ArrangeIconicWindows`: a minimized child is a caption bar `SystemInformation.MinimizedWindowSize.Width`
(160) pixels wide and as high as the caption and its border (`GetMinimizedMdiChildSize`), without client area or
resize margin, with its icon, its title (ellipsis) and three buttons (restore, maximize, close; 28 pixels wide, metric
`Window.MinimizedCaptionButtonWidth`). It goes to the first free slot of a grid that starts at the bottom left of the
MDI client (top left with `MdiChildrenMinimizedAnchorBottom = false`), fills a row left to right and wraps upward; the
children never overlap. A minimized child is dragged by its caption and stays where it is put (`NTMinimizedMoved`);
a double click on the caption or the restore button restores it. The other minimized children are packed again, in
their order, when a child is minimized or restored and when the client is resized; `LayoutMdi(MdiLayout.ArrangeIcons)`
puts all of them back in the grid (`MdiMinimizedTests`). Before, every minimized child was put at the same place, with
the 46 pixel buttons of the normal chrome clipped to 160 x 28 (the icon over the buttons, no title) and could not be
moved.

![Minimized MDI children: a Windows 11 screenshot before; windows11-light and classic after (headless)](images/mdi-minimized.png)

**Custom title bars** (`WindowChrome`, WPF-compatible; `Form.NT.WindowChrome.cs`, `NTFormChrome.HitTestChrome`,
docs/WINDOWCHROME.md). With `Form.WindowChrome` set, `NTFormChrome.GetPadding` keeps only the invisible margin and the
borders of `NonClientFrameEdges` (`GetChromePadding`): the client area covers the caption and the visible borders,
`Size` stays. The non-client paint draws the margin and the kept borders; the border, the rounded corners (per corner)
and the theme caption buttons are drawn over the content: in the window overlay of a top-level form
(`NTPaintWindowOverlay`, `GetOverlayAreas` repaint them after a scroll), after the children of an MDI child
(`NTPaintAfterChildren`). `GlassFrameThickness` paints the caption color under the content (`Form.OnPaintBackground`).
`NTFormChrome.HitTestChrome` answers the platform hit test (`IPlatformWindowSink.HitTest`: `Caption`, the edges,
`MinimizeButton`/`MaximizeButton`/`CloseButton`, which the Win32 backend maps to `HTMINBUTTON`/`HTMAXBUTTON`/`HTCLOSE`
and delivers to WinForms-NT as client messages; the other backends treat them as client) and routes the mouse in
process (`NTTopLevelWindow.HitTest` → `Form.NTRouteThroughChrome`): the caption band, the theme buttons, the resize
border and `Caption` controls are non-client input of the form (double click, system menu, the buttons, the in-process
drag of MDI children), so the controls there get no mouse unless they are hit-test visible in the chrome. The theme
caption buttons are push buttons of the form's accessible object. Android and iOS ignore the chrome.

![The Gallery's custom title bar demo (headless)](images/windowchrome/demo-100.png)

`ShowDialog` runs a nested dispatcher loop and blocks input to the other windows.

**Window (system) menu.** DefWindowProc's system menu is managed (`Controls/ToolStrips/NTSystemMenu.cs`): Alt+Space
(the WM_SYSCHAR ' ' that no menu bar used), a click on the caption icon and a right click on the caption open a
`ToolStripDropDownMenu` with Restore, Move, Size, Minimize, Maximize and Close (Alt+F4; Ctrl+F4 and Next for an MDI
child, whose menu Alt+- opens; Close is the bold default item, run by a double click on the icon). As user32, a window
without minimize and maximize boxes has no Restore/Minimize/Maximize (and no Size with a fixed border); the items are
enabled from the window state, the border style and the boxes; a form without a control box has no system menu.
Alt+F4 is handled by WinForms-NT after `ProcessCmdKey` and `KeyDown` (so an application can take it, as on Windows);
the Win32 backend no longer passes Alt+F4 and Alt+Space to DefWindowProc. On macOS, Option+Space types a
non-breaking space and does not open the menu. Move and Size run the keyboard loop of DefWindowProc
(`NTSystemMenu.Tracker`, which takes every key while it runs): the arrows move the window by 8 pixels; for Size the
first arrow selects the border (an arrow of the other axis adds the other border of the corner) and the next ones move
it within the minimum and maximum sizes; Enter or a mouse press keeps the bounds, Escape restores them. The same loop
moves and sizes MDI children inside their MdiClient. The system menu of a maximized MDI child in the menu strip
(`MdiControlStrip`) uses the same items.

**Tabbed MDI** (WinForms-NT extension, `Form.NT.MdiTabs.cs`, `MDI/MdiClient.NT.Tabs.cs`, `MDI/MdiTabStrip.cs`). An MDI
container shows its children as overlapping windows (`MdiDisplayMode.Windows`, the Windows Forms behavior) or as tabs
(`MdiDisplayMode.Tabs`), switchable at run time:

```csharp
form.MdiDisplayMode = MdiDisplayMode.Tabs;            // this container (default: Application.DefaultMdiDisplayMode)
form.MdiTabAlignment = TabAlignment.Bottom;            // Top (default) or Bottom; Left/Right throw
form.ShowMdiTabCloseButtons = false;                   // default true
form.MdiDisplayModeChanged += ...;                     // the MDI client switched
Application.SetDefaultMdiDisplayMode(MdiDisplayMode.Tabs);   // every container that does not set its own
Application.ResetDefaultMdiDisplayMode();              // back to the platform default
```

`Application.DefaultMdiDisplayMode` is `Tabs` on Android and iOS phones (smallest screen side under 600 logical
pixels: overlapping windows do not fit a phone) and `Windows` elsewhere, desktops and tablets included. In the Tabs
mode the `MdiClient` hosts an `MdiTabStrip` as a child window outside `Controls` (`NTAddChildWindow`) at the top or
bottom of its client area and lays every visible child over the rest (`NTTabContentBounds`); a tabbed child has no
caption and no borders (`NTBorderPadding` is empty), and the children other than the active one are neither painted
nor hit-tested (`Control.NTIsObscured`, checked by `NTPainter` and `NTTopLevelWindow.HitTest`), so only the active
child costs painting time. The strip is painted with the theme's `TAB` parts like the TabControl (the pane edge, the
tabs, the larger active tab opening on the child; the classic raised edges in the classic theme), the `TOOLBAR`
hot/pressed parts behind the close and overflow buttons and the `Close`/`ChevronDown` glyphs; it is laid out left to
right with the tabs on top and mirrored for `RightToLeft` (first tab on the right, icon on the right, close button on
the left) or flipped for the bottom (the parts are drawn upside down, the content is not). Sizes are logical pixels,
so HiDPI only scales the drawing. Behavior:

- A tab per visible child, in the tab order (`MdiClient.NTTabOrder`: creation order, then reordered by dragging);
  hidden children have no tab. The tab shows the child's `Text` (ellipsis beyond 200 pixels, the full title in a
  tooltip) and `Icon` (when `ShowIcon`), and a close button; a middle click closes the tab; the context menu has Close,
  Close Others and Close All (each child can cancel its own closing in `FormClosing`, which keeps its tab; closing
  goes through `Form.Close`, so the reason is `UserClosing`). When the tabs do not fit, the strip shows the tabs from
  the first visible one (always including the active tab) and an overflow button that lists all of them.
- A click on a tab activates the child (`Form.Activate`: `ActivateMdiChild`, `MdiChildActivate`) and moves the
  keyboard focus into it; the strip itself never takes the focus. Ctrl+Tab/Ctrl+Shift+Tab (and Ctrl+F6) follow the tab
  order, Ctrl+F4 closes the active child.
- `MdiChildren`, `ActiveMdiChild`, `ActivateMdiChild`, `MdiChildActivate` and the menu merging of the active child are
  unchanged; the merged control box of a maximized child (`MdiControlStrip`) is not shown in the Tabs mode. The window
  list (`MdiWindowListItem`) follows the tab order.
- Window states: entering the Tabs mode restores minimized children; in the Tabs mode `WindowState` keeps
  `Normal`/`Maximized` without applying them and ignores `Minimized`; bounds set by the application are kept as the
  normal bounds (`Form.SetBoundsCore` defers them) and applied when going back to the Windows mode, which also lays a
  maximized child over the client and merges its control box again. The system menu of a tab (Alt+-) has only Close
  and Next.
- `LayoutMdi` (cascade, tiles, arrange icons) does nothing in the Tabs mode: switching to the Windows mode is the
  application's choice (the Gallery's MDI demo disables those items in the Tabs mode).

The Gallery has an MDI demo (File > MDI, or `Gallery --mdi [tabs]`) with a Tabs toggle (Ctrl+T), the tab position and
close button options, the window list and a merged child menu.

![The Gallery's MDI demo in the Tabs mode (SDL3 on X11)](images/gallery-mdi-tabs.png)

## Input

Platform input reaches `NTTopLevelWindow`, which hit-tests the control tree, tracks mouse enter/leave/hover, the
capture and double clicks, and routes keys to the focused control. The keyboard pipeline is the Windows Forms one:
`Application.FilterMessage` → `PreProcessControlMessage` (`ProcessCmdKey`, `IsInputKey`, `ProcessDialogKey`,
mnemonics) → `ProcessKeyMessage` (`KeyPreview`, `KeyDown`/`KeyPress`/`KeyUp`) → the control's default handling.
Because applications override `ProcessCmdKey(ref Message, Keys)` and friends, a `Message` value is created for
those calls (with the WM_KEYDOWN/WM_CHAR identifiers); it is only a compatibility carrier.

**IME.** The platforms deliver the composition (`IPlatformWindowSink.OnTextComposition`) and the committed text
(`OnTextInput`). Where Windows Forms called ImmNotifyIME(NI_COMPOSITIONSTR, CPS_COMPLETE), WinForms-NT calls
`IPlatformWindow.CompleteComposition` (`Control.NTCompleteComposition`): the input method commits its composition
(Win32: ImmNotifyIME; macOS: the marked text is inserted and the input context discards it; iOS: the marked text is
committed and the keyboard told; Android: `finishComposingText` and a new input session; the headless platform
simulates an input method with `Compose`/`CommitComposition`; SDL: not yet). MaskedTextBox uses it when a composition
starts without a free edit position, and for the Korean one-character composition when the mask is full.

**System notifications.** `Microsoft.Win32.SystemEvents` does not work off Windows and is not fed by the platforms.
A platform reports a change of the user's preferences with the public `PlatformEvents.OnUserPreferenceChanged`
(Win32: WM_SETTINGCHANGE "intl"; macOS and iOS: NSCurrentLocaleDidChangeNotification; Android: a configuration change
of the locales, handled without restarting the activity; SDL: not yet): for `UserPreferenceCategory.Locale` the cached
culture data is refreshed, then `Application.NTUserPreferenceChanged` reaches the controls that upstream subscribed to
SystemEvents.UserPreferenceChanged (UpDownBase reformats its text, DateTimePicker its fields, MonthCalendar its
layout).

## Accessibility

The controls are windowless, so a form is one drawn surface for the platform: screen readers only learn about its
controls through an accessibility bridge. WinForms-NT keeps the Windows Forms model (`AccessibleObject`: role, name,
value, description, help, keyboard shortcut, states, bounds, children, default action, `AccessibilityNotifyClients`,
`RaiseAutomationNotification`, `RaiseLiveRegionChanged`) and exposes it per window.

- **The tree** (`Platform/PlatformAccessibilityTree.cs`). Each top-level window whose platform window has a bridge
  (`IPlatformWindow.Accessibility`, an `IPlatformAccessibility`) gets a `PlatformAccessibilityTree`. Nothing is built
  until the backend calls `Activate` (an assistive technology asked for the window), so the bridge costs nothing
  without a screen reader. Once active, the tree builds on the UI thread, after painting (throttled to 100 ms, at once
  after a focus change or an action), an immutable snapshot of the `AccessibleObject` tree: `PlatformAccessibleNode`
  (role, name, value, states, bounds in window units, visible bounds clipped by the containers, the actions the node
  supports, range, scroll state, text selection, item and cell positions, `Control.Name` as automation id). Node ids
  are stable across snapshots and unique in the process. The new snapshot is compared with the previous one and the
  differences raised as events (focus, name, value, state, selection, structure, bounds, scroll; alerts and
  announcements from the notifications), on the UI thread. Snapshots are read from any thread without locking (UI
  Automation calls on its own threads, Android's accessibility on the main thread while WinForms runs on its own);
  `Perform` runs an action on the UI thread (queued from another thread, so an action that opens a modal dialog does
  not block the screen reader); `PerformLater` always queues it, for macOS and iOS, whose accessibility calls arrive on
  the UI thread (a button that shows a modal dialog must not run the dialog inside the screen reader's request).
- **The accessible objects.** Where Windows Forms got answers from the native control (OLEACC proxies: the value of
  an edit, the role of a list box, the position of a track bar), `NTAccessibility` answers them (default roles, values,
  states, default actions, ranges, scroll state, set value). The items of ListBox, CheckedListBox, ListView, TreeView
  and TabControl are accessible objects (`NTItemAccessibleObjects.cs`) with selection, toggle, expand/collapse and
  scroll-into-view actions; tool strips and menus have theirs (`ToolStrip.Accessibility.NT.cs`); the message box
  exposes its caption and text as static texts. The upstream UI Automation providers (`UiaCore`, the
  `*AccessibleObject` classes that implement `IRawElementProvider*`) are not ported: the bridges build the platform
  providers from the snapshots instead.
- **Mappings** (`PlatformAccessibilityMapping`, tested on every OS): MSAA roles and states to Android class names, the
  NSAccessibility roles and subroles of macOS, the UIAccessibility traits of iOS and the AT-SPI2 roles, states and action names of Linux; which nodes a screen reader stops
  on; what a tap does (the default action, else toggle, select, focus). The UI Automation mapping is `Win32UiaMapping`.
- **Win32: UI Automation** (`Win32Accessibility.cs`). `WM_GETOBJECT(UiaRootObjectId)` activates the tree and returns
  the root fragment with `UiaReturnRawElementProvider`. Every node is a source-generated COM object
  (`[GeneratedComClass]`, `ComWrappers`, no built-in COM marshalling) implementing `IRawElementProviderSimple`,
  `Fragment`, `FragmentRoot` and the Invoke, Toggle, Value, RangeValue, ExpandCollapse, SelectionItem, Selection,
  Scroll and ScrollItem patterns its actions allow; hit testing and focus come from the snapshot. Events are UIA
  focus, property changed, structure changed, selection, system alert and notification events (Narrator, NVDA, JAWS).
- **macOS: NSAccessibility** (`MacAccessibility.cs`). A run-time subclass of `NSAccessibilityElement`
  (`WinFormsNTAccessibilityElement`) answers from the snapshot: role, subrole, role description, label, value,
  min/max, help, identifier, frame, parent, children, enabled/focused/selected/expanded, hit test, and the press,
  increment/decrement, set value, focus, select, expand and scroll-to-visible actions (`isAccessibilitySelectorAllowed:`
  hides those a node does not support). Containers without a name (panels) are not elements: their children belong to
  the next element up. The content view returns the elements as its accessibility children. Events are posted as
  `NSAccessibility` notifications (focused element, value, title, selected children, layout, row expanded/collapsed,
  announcements).
- **Android: AccessibilityNodeProvider** (`AndroidAccessibility.cs`). The `WinFormsView` returns a node provider whose
  virtual views are the nodes of the visible windows (the topmost full-screen window and the popups above it): class
  name, text, hint, state description, pane title, checkable/checked, editable, password, selected, focused,
  accessibility focus, range info, collection and collection item info, bounds in the screen and the parent, and the
  actions (accessibility focus, click, focus, select, scroll forward/backward, set text, expand/collapse, set
  progress, show on screen). Touch exploration (TalkBack) is the hover events of the view: the element under the
  finger gets hover enter/exit. Tree events become accessibility events (view focused, selected, clicked, scrolled,
  window content changed with the change types; announcements with `announceForAccessibility`).
- **iOS: UIAccessibility** (`IOSAccessibility.cs`). The `WinFormsView` is the accessibility container of the visible
  windows: `accessibilityElements` returns one `UIAccessibilityElement` per node VoiceOver stops on, in reading order
  (a flat list: list, tree and tab strip items are elements, their containers are not), with label, value, hint,
  identifier, traits and frame; `accessibilityActivate` runs the click action, `accessibilityIncrement`/`Decrement`
  adjust ranges, `accessibilityScroll:` scrolls the nearest scrollable container. Tree events become layout changed,
  screen changed (a window shown or closed), page scrolled and announcement notifications.
- **Linux (Wayland, X11 and SDL3): AT-SPI2** (`src/Shared/Linux`: `AtSpiApplication.cs`, `AtSpiWindow.cs`, `DBus/`,
  compiled into the three Linux backends, the window described through `IAtSpiWindowHost`; Orca, accerciser, libatspi test tools).
  Neither SDL3 nor an X window has accessibility of its own, so the bridge is WinForms-NT's. A background thread
  connects to the accessibility bus (`AT_SPI_BUS_ADDRESS`, else `org.a11y.Bus.GetAddress` on the session bus), embeds
  the application in the registry (`org.a11y.atspi.Socket.Embed`) and asks it whether an assistive technology listens
  to events (`GetRegisteredEvents`, then the `EventListenerRegistered` signal): the trees are activated then, or when a
  client first asks for a window. The application root (`/org/a11y/atspi/accessible/root`: Accessible, Application)
  has the shown windows as children; the root of a window is `/org/a11y/atspi/accessible/w<n>` (a frame, a dialog for
  a modal form, a window or menu for a popup; tooltips have no bridge) and every other node
  `/org/a11y/atspi/accessible/<node id>`, with `Accessible` (name, description, help, parent, children, index, role,
  role name, the state set, attributes: class, id, level, posinset/setsize, row/column), `Component` (extents in screen
  pixels on X11 and window pixels on Wayland, which has no global coordinates; contains, hit test, grab focus, scroll
  to), `Action` (the default action first: click, toggle, select, expand, collapse, scroll), `Value` (ranges; setting
  CurrentValue), `Text` (text boxes and labels: text, character count, caret, text at/before/after an offset by
  character, word, sentence and line, the wrapped lines of a multi-line text box from `GetFirstCharIndexFromLine`,
  character and range extents and offset at a point from the text box, selection), `EditableText` (set, insert, delete,
  cut, copy, paste) and `Selection` (containers of selectable items) as the node allows. Roles, states and action names
  come from the AT-SPI part of `PlatformAccessibilityMapping` (`PlatformAccessibilityMapping.AtSpi.cs`). Tree events
  become `Event.Object` signals (`StateChanged` focused/checked/selected/expanded/enabled/showing..., `PropertyChange`
  accessible-name/accessible-value, `ChildrenChanged` add/remove computed against the previous snapshot,
  `TextChanged` insert/delete from the difference of the old and new text, `TextCaretMoved` and
  `TextSelectionChanged` (checked when the caret of the focused editor moves, `IPlatformWindow.SetTextEditing`),
  `SelectionChanged`, `VisibleDataChanged`, `Announcement` for alerts and live regions), `Event.Focus.Focus`, and
  `Event.Window` `Activate`/`Deactivate`/`Create`/`Destroy` from the SDL window focus, show and hide. Threads: D-Bus
  messages are read and answered on a reader thread from the immutable snapshots; actions go through
  `PlatformAccessibilityTree.Perform` (queued to the UI thread, so a button that opens a modal dialog does not block
  the screen reader); what needs the controls (text extents, caret, clipboard) runs on the UI thread through
  `PlatformAccessibilityTree.Invoke`; events are raised on the UI thread and written by a writer thread. The D-Bus
  client is WinForms-NT's own (`DBusConnection`, `DBusMessage`, `DBusWriter`/`DBusReader`: Unix socket, EXTERNAL
  authentication, the marshalling of the types AT-SPI2 uses, both byte orders on input; no reflection, trimming and AOT
  safe): AT-SPI2 needs a small part of D-Bus, and Tmds.DBus.Protocol would add a dependency (and System.IO.Pipelines)
  whose API changes between versions for little code saved. `NO_AT_BRIDGE=1` (the GTK switch) or
  `WINFORMS_NT_ATSPI=0` turn the bridge off; `WINFORMS_NT_ATSPI_DEBUG=1` logs the connection and the events. Text
  offsets are characters (code points), as AT-SPI2 counts them: the bridge converts the offsets of every Text call,
  property and event from and to the UTF-16 indexes of the snapshot (`AtSpiText.ToUtf16`/`ToCodePoints`; a surrogate
  pair is one character). `GetRelationSet` gives the relations of the node (below). A container is a panel when it has
  a name (a GroupBox, a tab page, a panel with an AccessibleName) and a filler without one (a layout panel: Orca does
  not announce it, as GTK's boxes). When the connection to the accessibility bus closes (the bus or the registry
  restarted), the bridge connects again in the background (0.5 s, then doubling up to 30 s) to the bus the session
  bus names now, embeds the application again and announces its shown windows (tools/linux/atspi-smoke.sh restarts
  the bus of its session and finds the application again).
- **Relations** (`Platform/PlatformAccessibilityTree.Relations.cs`, `Accessibility/AccessibleObject.NT.Relations.cs`).
  Each snapshot resolves the relations of the accessible objects (`AccessibleObject.NTRelations`) to node ids, with
  their reverse: labelled by / label for (the label before a control in the tab order, the rule that gives a text box
  its name and upstream's UI Automation LabeledBy; not for controls named by their own text), member of (the radio
  buttons of a container, the node included), controller for / controlled by (a combo box and its list, a tab and its
  page). Bridges: AT-SPI2 `GetRelationSet` (LABELLED_BY, LABEL_FOR, CONTROLLER_FOR, CONTROLLED_BY, MEMBER_OF), UI
  Automation LabeledBy and ControllerFor, macOS `accessibilityTitleUIElement`, `accessibilityServesAsTitleForUIElements`
  and `accessibilityLinkedUIElements`, Android `setLabeledBy`/`setLabelFor`.
- **Text navigation** (`Platform/PlatformAccessibleText.cs`, `PlatformAccessibilityTree.Text.cs`). A text element
  (an `AccessibleObject` with an `NTTextSource`: TextBox, MaskedTextBox, RichTextBox, the edit field of a ComboBox, the
  edit of an up-down) gets a `PlatformAccessibleText` in each snapshot: its characters (bullets for a password box,
  the rich engine's line break marks as line feeds), caret, selection, visual lines after word wrap and visible range,
  and the unit boundaries every bridge moves by (character with surrogate pairs and CR LF, word with the spaces after
  it, punctuation on its own, line, paragraph, document; UI Automation's Format and Page fall back to word and
  document; Android's segments are the words without the spaces). The bounds of a range and the character at a point
  are asked on the UI thread (`GetTextBounds`, `GetTextIndexAt`: one rectangle per visual line, clipped to the text
  area); `SetTextSelection` moves the caret or selects. A snapshot whose caret or selection changed raises
  `TextSelectionChanged`; `ValueChanged` carries the previous text. Bridges: UI Automation `ITextProvider2` with
  `ITextRangeProvider` ranges (`Win32AccessibilityText.cs`: Move, MoveEndpointByUnit/ByRange, ExpandToEnclosingUnit,
  CompareEndpoints, GetText, FindText, GetBoundingRectangles, Select, the caret range) and the TextChanged and
  TextSelectionChanged events; the NSAccessibility text attributes (`MacAccessibility.Text.cs`: number of characters,
  selected text and range, visible range, string, attributed string and frame for a range, line for an index, range
  for a line, insertion point line; AXSelectedTextChanged; a multi-line text is an AXTextArea); Android's movement
  granularities with ACTION_NEXT/PREVIOUS_AT_MOVEMENT_GRANULARITY (the caret follows the traversal, which raises
  TYPE_VIEW_TEXT_TRAVERSED_AT_MOVEMENT_GRANULARITY), ACTION_SET_SELECTION, TYPE_VIEW_TEXT_SELECTION_CHANGED and
  TYPE_VIEW_TEXT_CHANGED with the removed and added counts; iOS `UIAccessibilityReadingContent` (the line under the
  finger, a line's content and frame, the page) and the insertion point in the hint of a focused text; AT-SPI2's Text
  interface for every text element (`src/Shared/Linux/AtSpiWindow.cs`).
- **Text attributes** (`Platform/PlatformAccessibleText.Attributes.cs`). Each text snapshot carries its formatting:
  `DefaultAttributes` (the font and colors of the control: a TextBox, MaskedTextBox or combo edit field is one run of
  them) and `Runs` (a RichTextBox: one `PlatformTextRun` per character format of its document, the row marks and
  paragraph separators in the format of their paragraph mark), each a `PlatformTextAttributes`: font name, size in
  points, weight (400/700), italic, underline (links are underlined), strikethrough, fore and back colors (the
  control's for the automatic colors), hidden, superscript/subscript, link. A password box has no formatting.
  `GetRun`, `GetRuns`, `TryGetUniform` (one value over a range, else mixed) and `FindAttribute` serve every bridge.
  UI Automation: `ITextRangeProvider.GetAttributeValue` for FontName, FontSize, FontWeight, ForegroundColor,
  BackgroundColor (COLORREF), IsItalic, UnderlineStyle, StrikethroughStyle, IsHidden, IsSuperscript, IsSubscript and
  IsReadOnly (the reserved mixed value when a range has several, the not-supported value for the others) and
  `FindAttribute` (the first or last run of equal values inside the range); `ScrollIntoView` scrolls the text so that
  the range is at the top or the bottom of the view without moving the caret (`PlatformAccessibilityTree.ScrollTextIntoView`,
  `NTTextEngine.ScrollIndexIntoView`; also AT-SPI2's `ScrollSubstringTo`). macOS: `accessibilityAttributedStringForRange:`
  with AXFont (name, family, visible name, size), AXForegroundColor and AXBackgroundColor (CGColors), AXUnderline,
  AXStrikethrough, AXSuperscript; `accessibilityStyleRangeForIndex:` is the run. AT-SPI2: `GetAttributes`,
  `GetAttributeRun` (with or without the defaults), `GetAttributeValue`, `GetDefaultAttributes` with the ATK names
  (family-name, size, weight, style, underline, strikethrough, fg-color and bg-color as "r,g,b", invisible,
  text-position). Android: the text of a rich text box node is a `SpannableString` with parcelable spans (StyleSpan,
  UnderlineSpan, StrikethroughSpan, color, typeface and relative size spans, URLSpan for links). iOS: the elements
  answer `accessibilityAttributedValue` (UIFont, colors, underline and strikethrough of the runs).
- **iOS text input for VoiceOver** (`IOSAccessibility.TextInput.cs`). Every text element (not a password box) has an
  `accessibilityTextInputResponder`: a `WinFormsAccessibleTextInput` (a `UIResponder` implementing `UITextInput` over
  the snapshot: text in a range, selected range, positions by character and by line, geometry from
  `GetTextBounds` in the view's coordinates, UIKit's string tokenizer for words and sentences), so that VoiceOver's
  rotor moves the insertion point by character and word and selects text as in a UITextField; setting its selected
  range calls `SetTextSelection`, its edits (dictation, the rotor's edit actions) set the value. A multi-line text has
  the WordProcessing `accessibilityTextualContext`, a cell's text Spreadsheet. The element VoiceOver holds is updated
  on value, name, state and caret events, and the text input tells its input delegate (VoiceOver) that the text or
  the selection changed.
- **Inner items and tables** (`Platform/PlatformAccessibilityTable.cs`). A table is a node with a `TableSize` (a
  DataGridView: its visible rows and columns; a month of a MonthCalendar: six weeks of seven days; the property
  grid's view: its entries); its cells have a `CellPosition` (row, column), the column headers (-1, column), the row
  headers (row, -1). The accessible objects behind them: `ComboBox.ComboBoxAccessibleObject` (the edit field and a
  list of the items, which a screen reader selects without opening the list; bounds while dropped down), the
  DataGridView objects (cell value editing, check box toggling, scroll into view), `MonthCalendar.NT.Accessibility.cs`
  (previous/next buttons, one table per month with the day names as column headers, the today link),
  `PropertyGridView.NT.Accessibility.cs` (entries as rows: label, value, set value through the type converter,
  expand/collapse), `ScrollBar.NT.Accessibility.cs` (arrows, page areas, thumb). Bridges: UI Automation Grid, Table,
  GridItem and TableItem (a month calendar is a Calendar); macOS AXTable rows, row and column counts, column headers,
  cell for a column and row, row and column index ranges of a cell; Android CollectionInfo with the table's shape
  and CollectionItemInfo of the cells (headers as headings); iOS cells read with their row and column header in the
  hint (the rows that hold cells are not elements); AT-SPI2 Table and TableCell (`AtSpiWindow.Table.cs`).
- **Tables: selection, spans, ListView details, virtualization** (`Platform/PlatformAccessibilityTree.Tables.cs`). A
  table node carries its `TableSelectionModes` (whole rows, whole columns, multiple), its `SelectedRows` and
  `SelectedColumns` (indexes in all its rows); `SelectTableRow`/`SelectTableColumn` replace, add to or remove from the
  selection on the UI thread (a DataGridView selects its rows or columns in the row and column modes, the cells of
  the row or column in the cell mode; a ListView its items). A cell has a `CellSpan` (`AccessibleObject.NTCellSpan`;
  no WinForms control merges cells, the bridges carry what an accessible object reports). A ListView in details view
  is a table: its first child is a row of column headers (a click is a ColumnClick), its items are rows (DataItem in
  UI Automation, table rows in AT-SPI2, AXRow on macOS) whose children are one cell per column (the sub-item texts).
  Virtualization: a container with more than `VirtualizationThreshold` (200) rows (a DataGridView, a ListView, virtual
  mode included) returns `NTRealizedChildren`, the frozen rows and the rows in view with a margin of
  `VirtualizationMargin` (30), instead of a node per row; the table keeps its full size. `RealizeCell` scrolls a row
  into view and rebuilds the snapshot when a client asks a table for a cell it does not hold (UI Automation
  `GetItem`, AT-SPI2 `GetAccessibleAt`, macOS `accessibilityCellForColumn:row:`); `FindItem` searches all the children
  of a container on the UI thread and realizes the match (UI Automation `ItemContainer.FindItemByProperty` by name,
  value or selection; `VirtualizedItem.Realize` scrolls an element into view). Android's CollectionInfo and iOS's
  hints give the full size; TalkBack and VoiceOver scroll the grid to reach the other rows. Bridges: UI Automation
  Selection on tables, GridItem RowSpan/ColumnSpan; AT-SPI2 `NSelectedRows`/`NSelectedColumns`,
  `GetSelectedRows`/`GetSelectedColumns`, `Is(Row|Column)Selected`, `Add/Remove(Row|Column)Selection`, extents and
  spans; macOS `accessibilitySelectedRows` (settable), `accessibilitySelectedColumns`, row and column index ranges
  with the span; Android CollectionInfo selection mode and CollectionItemInfo spans.
- **The upstream UI Automation members.** `AccessibleObject.RaiseAutomationEvent`, `RaiseAutomationPropertyChangedEvent`
  and `InternalRaiseAutomationNotification` (with `UIA_EVENT_ID`, `UIA_PROPERTY_ID` and a managed `VARIANT` in the
  upstream namespaces, `UiaIdentifiers.NT.cs`) are called where upstream calls them (buttons, check boxes, radio
  buttons, the combo box drop-down, the check box cell, the rich text box) and reach the tree of the window: the tree
  is marked out of date (a focus event refreshes the focus), a notification is announced. `Control.IsAccessibilityObjectCreated`,
  `SupportsUiaProviders` and `ReleaseUiaProvider` exist for the code and tests that ask; `ReleaseUiaProvider(HWND)` drops
  the accessible object (a tool strip's items' too), `Control.HWND`/`InternalHandle` give the handle as upstream's
  `HWND` (`Accessibility/HWND.NT.cs`). Upstream's internal accessibility types that tests derive from exist on the
  WinForms-NT objects: `ComboBox.ComboBoxChildEditUiaProvider` is the edit field (raising the text events of
  upstream on key up, mouse down, text and selection changes when the accessible object exists),
  `ComboBoxAccessibleObject.ItemAccessibleObjects` the item objects by entry (dropped with removed items),
  `ListView.ListViewAccessibleObject` the list view's (with `AnnounceColumnHeader` and the group state notification),
  `ListViewItem.ListViewItemBaseAccessibleObject` a base for item objects (items raise the focus event when focused and
  the selection event when the focused item is selected, the list view the focus event of its focused item).
- **The headless platform** has a recording bridge (`HeadlessAccessibility`): tests activate the tree, read the
  snapshots, perform actions and check the events (tests/System.Windows.Forms.Tests/AccessibilityTests.cs).

Verification of the text and table support: tests/System.Windows.Forms.Tests/AccessibilityTextTests.cs and
AccessibilityItemTests.cs (headless), tests/System.Windows.Forms.Win32.Tests/AccessibilityTextIntegrationTests.cs
(UIA client on CI windows-latest), tools/mac-smoke (CheckTextAndTables), tools/android-a11y (traversal, grid,
combo item), samples/Gallery.iOS/AccessibilitySmoke.cs (reading content, cell hint), tools/linux/atspi-smoke.sh
(Table, TableCell, combo edit Text).

Verification: the Win32 provider is driven by an out-of-process UI Automation client on CI windows-latest (Windows
PowerShell with System.Windows.Automation: names, control types, automation ids, Invoke, Toggle, Value, SelectionItem,
focus and hit testing; tests/System.Windows.Forms.Win32.Tests/AccessibilityIntegrationTests.cs); the macOS elements by
tools/mac-smoke on CI macos-latest, through the elements and through the AX API (`AXUIElementCreateApplication`, the API
of assistive applications); Android by tools/android-a11y (an out-of-process client using UiAutomation, the service
connection of `uiautomator`, against the Gallery: reads the tree, accessibility focus, set text, click, a message box
read and closed, scroll, the events); iOS by the Gallery smoke run of the iOS CI job (the elements of the view, a double
tap on a button, the message box read); Linux by tools/linux/atspi-smoke.sh on CI ubuntu-latest (Xvfb, a private D-Bus
session with at-spi2-core, the AtSpiSmoke form and an out-of-process libatspi client, tools/linux/atspi_probe.py, run
without and with the client cache of libatspi as Orca uses it: the application on the desktop, roles, names, states,
interfaces, extents and hit test, a button pressed and a check box toggled through Action, text read by character, word
and line, text set and inserted, the caret moved, a track bar set, a list item selected, and the focus, state, name,
text and caret events; the Gallery tree was also read by hand). The keyboard operation of the common controls is covered
by tests/System.Windows.Forms.Tests/KeyboardAccessibilityTests.cs.

## Colors and theme

`SystemColors` on Linux and macOS is a fixed table that does not match Windows. Controls keep using
`SystemColors` values (so property values compare as in Windows Forms) and `NTTheme.Resolve` maps system colors to
the Windows 10/11 palette when painting. `Application.SetColorMode(SystemColorMode.Dark)` switches to the .NET dark
palette. On Android and iOS the default themes are the native ones (android-light/dark, ios-light/dark: see
docs/THEMES.md, "Theme families and the mobile platforms").

## Theme engine and visual styles

Everything WinForms-NT paints that the application does not choose comes from a **theme**
(`NT/Theming/NTThemeDefinition.cs`), a data model loaded from JSON:

- `palette`: named colors. The `KnownColor` names ("Control", "Window"...) are the system colors returned by
  `NTTheme.Resolve`; the other names ("Accent", "Button.Face", "ScrollBar.Thumb", "Window.Caption.Back"...) are used by
  the parts and by the managed controls (`NTScrollBar`, `NTBorders`, `NTFormChrome`, `ToolTip`). Values are `#RRGGBB`,
  `#AARRGGBB`, `@OtherName`, a known color name, optionally with `/NN%` opacity.
- `metrics`: named integers.
- `parts`: `NTPartStyle` records keyed by `CLASS`, `CLASS/part`, `CLASS/part/state` (uxtheme class names and vssym32
  numbers, 0 = any) or a `VisualStyleElement` path (`Button.PushButton.Hot`). The style of an element is the merge of
  `*`, `CLASS`, `CLASS/part`, `CLASS/0/state`, `CLASS/part/state`. A record describes a shape (rect, ellipse, pointer),
  fill (optionally a vertical gradient), border (width, sides, radius), inset, fixed size, a glyph (check, dot,
  arrows, chevrons, caption buttons, size grip...), an optional 9-slice image, the text color, content margins and the
  answers to `GetColor`/`GetInteger`/`GetMargins`/... queries.
- `basedOn`: a theme only overrides what it defines (the built-in dark theme is the light theme's parts with a dark
  palette).

The built-in `windows11-light` and `windows11-dark` themes are embedded JSON files (`NT/Theming/Themes`). `NTTheme.Current`
is the light or dark theme depending on `Application.ColorMode`; `NTTheme.Load(stream)` reads a theme and
`NTTheme.SetTheme(theme)` installs it (internal API for now). `NTThemePainter` draws part styles with generic
primitives; `NTVisualStyles` answers the uxtheme queries for `VisualStyleRenderer` (which is always supported) and for
the `*Renderer` classes. Drawing code should never contain color literals: add a palette name or a part style.

`ControlPaint` and the ToolStrip renderers draw through the theme too: the frame controls and 3D edges of
`ControlPaint` are theme parts (`NTThemedFrames`) when visual styles are rendered, and the classic `NTClassic`
frames otherwise or in a theme with the metric `ControlPaint.Classic` (the `classic` theme). `Application.RenderWithVisualStyles`
follows `Application.VisualStyleState` as on Windows (changing it lays out and repaints every window, like
WM_THEMECHANGED). See docs/THEMES.md (ControlPaint and the classic frame controls).

**VisualStylesMode.Net11.** The .NET 11 modern look of TextBoxBase, UpDownBase, ComboBox and GroupBox is ported from the
dotnet/winforms sources (`Rendering/ModernControlVisualStyles.cs`, `ModernControlColorMath.cs`, `ModernFieldStroke*.cs`,
`Rendering/Button/PopupButtonColorMath.cs`, `GroupBox.Modern.cs`; `ComboBox.Modern.cs` combines the metrics of
upstream's `ComboBox.Modern.cs` with the painting of its `ModernComboAdapter`). Only the .NET 10 API is exposed: the
`VisualStylesMode` enum and `Control.VisualStylesMode` already exist; .NET 11's `SystemVisualSettings` is an internal
stand-in (focus border 1x1, text scale 1, the theme's accent). What replaces the native parts:

- TextBoxBase: the WM_NCCALCSIZE carve of the padding band (`ModernControlVisualStyles.GetFieldPadding`, plus the
  scroll bars, floored for a single line at the font height + 3) is the non-client padding (`NTNonClientPadding`);
  WM_NCPAINT's chrome (a rounded Fixed3D field, the strong bottom edge, the accent focus underline; flat FixedSingle and
  None) is painted by `NTPaintNonClient`. The scroll bars sit inside the border padding.
- UpDownBase: the side-by-side buttons (`UseSideBySideButtons`), the modern frame painted by the control and the
  focus underline when the edit has the focus.
- ComboBox: there is no native baseline to capture: `NTButtonRectangle` and `NTEditRectangle` use the modern metrics
  (the drop-down button is the scroll bar arrow width + 4 over the full height), and `NTPaintModern` paints the field
  clipped to its rounded shape, the selected item or the edit, the chevron button and the frame of the FlatStyle.
- GroupBox: the upstream file, with the semibold caption family looked up by name.

The focus underline appears at once (upstream animates it with `AnimatedFocusIndicatorRenderer`). Switching the mode
at run time relayouts the control (`GetVisualStylesModeChangeImpact` returns `Metrics` across the classic/modern
boundary; ComboBox's `Recreate` of upstream is not needed).

## Popups

A popup (dropdown, menu, tooltip, date picker calendar) is a **parentless control** shown with
`Control.NTShowPopup(owner, screenBounds, options)` (`NT/Hooks.Popup.cs`, `NT/NTPopupManager.cs`):

- its platform window is a `PlatformWindowKind.Popup` (or `Tooltip`, which never gets input) **owned** by the owner
  control's top-level window (`PlatformWindowOptions.Owner`). It is shown at screen coordinates and never takes the
  activation. Calling `NTShowPopup` again moves it (and re-creates the platform window if the owner window changed).
- `NTPopupOptions.TakesKeyboard`: while open, the keyboard goes to the popup (`NTWindowManager.KeyboardPopup`: keys
  typed in any window of the application reach the focused control of the popup, or the popup itself), and an Escape
  that no control processed asks it to close.
- `AutoClose` (default): a mouse press outside the popup and outside the popups opened from it (submenus: a popup
  whose owner is inside another popup is its child) asks it to close; `ConsumeOutsideClick` swallows that press
  (native combo box behavior); `ExcludedScreenArea` ignores presses on an area (e.g. the combo box button that
  toggles its own dropdown).
- the popup is asked to close when the application loses the activation and when its owner is hidden or destroyed.
- "asked to close" = `internal virtual void NTOnPopupCloseRequested(NTPopupCloseReason reason)` (the reasons have the
  values of `ToolStripDropDownCloseReason`); the default hides the popup with `NTHidePopup()`. `ToolStripDropDown`
  overrides it to raise Closing/Closed and honor AutoClose; a ComboBox dropdown just hides.
- `NTPopupManager.PlaceNear(anchor, size)` places a dropdown below (or above) an anchor rectangle, inside the working
  area; `FitToScreen` keeps any rectangle on screen.
- `ToolStripDropDown.Opacity` is the `Opacity` of the popup's platform window (layered window alpha on Win32,
  `alphaValue` on macOS, the layer opacity on iOS, the paint alpha on Android).

`ToolTip` is built on it: the window manager reports the control under the mouse (`ToolTip.NTOnMouseMove`,
`NTOnMouseLeave`, `NTOnMouseDown`, `NTOnKeyDown`, called by `NTTopLevelWindow`), and the tip is a `Tooltip` popup.

## Right to left

Windows Forms expresses right-to-left support with window styles; WinForms-NT computes the same styles from
`CreateParams` (as upstream) and caches them in the control (`Control.NT.RightToLeft.cs`):

- **`RightToLeft.Yes`** adds WS_EX_RTLREADING | WS_EX_RIGHT | WS_EX_LEFTSCROLLBAR. The controls flip their alignment
  as upstream (`RtlTranslateContent`/`RtlTranslateHorizontal`; check and radio glyphs on the right, the combo box button
  on the left, ToolStrip items, menus and DataGridView columns from the right) and pass `TextFormatFlags.RightToLeft`.
  `TextRenderer` keeps the GDI meaning of that flag (reading order only: DT_LEFT stays left; GDI+'s
  `StringFormatFlags.DirectionRightToLeft` also swaps Near and Far, which is compensated). WS_EX_LEFTSCROLLBAR puts the
  vertical scroll bar on the left (`Control.NTAddVerticalScrollBar`, `NTVerticalScrollBarBounds`: ScrollableControl,
  TextBox, ListBox and the combo box list, TreeView, ListView; the overlay indicator too). Tool tips read right to
  left (TTF_RTLREADING), the combo box list and the date picker calendar open from the right edge, the form caption
  reads right to left.
- **Bidirectional text.** System.Drawing.Managed implements the Unicode bidirectional algorithm and Arabic shaping:
  `DrawString`/`MeasureString`/`MeasureCharacterRanges` reorder and shape (with font fallback, e.g. from Selawik to
  DejaVu Sans for Hebrew and Arabic), `StringFormatFlags.DirectionRightToLeft` sets the paragraph direction. The text
  editor (`NTTextEditor.Bidi.cs`) draws a line that needs it (right-to-left characters, or a right-to-left editor) as
  one string and places the caret and the selection with the visual box of each character; the caret moves logically
  and Left goes forward in a right-to-left box. The rich text editor (RichTextBox) aligns right-to-left paragraphs to
  the right and draws each formatted run as one string (reordered and shaped by SDM), but places the caret and the
  selection in logical order.
- **`RightToLeftLayout`** (with `RightToLeft.Yes`) adds WS_EX_LAYOUTRTL on the controls that support it upstream: Form,
  TabControl, TreeView, ListView, MonthCalendar, DateTimePicker (and its calendar), ProgressBar, TrackBar, and the
  MdiClient of a mirrored form. `IsMirrored` is the cached WS_EX_LAYOUTRTL state (updated when the handle is created
  or recreated and by `UpdateStyles`).

**Mirroring** is implemented once, in the window manager. The x axis of a mirrored control grows from its right edge:

- *Coordinates.* `NTWindowOriginOnSurface`/`NTClientOriginOnSurface` stay the physical top-left corners; the children
  of a mirrored control are placed from the right edge of its client area (`Location.X` is measured from the right).
  `NTSurfaceToWindow`/`NTSurfaceToClient`/`NTClientToSurface`, `PointToScreen`/`PointToClient` (pixel mapping
  x → width − 1 − x) and `RectangleToScreen`/`RectangleToClient` (rectangles keep a positive width, as with
  MapWindowPoints) follow, and so do invalidation, `CreateGraphics` (a mirror transform) and the caret position given
  to the platform. `NTTopLevelWindow.HitTest` maps a point into a child's window coordinates by flipping it when the
  parent and the child have opposite directions, so mouse events, capture and hover carry logical coordinates. The
  platform hit test of a mirrored form maps the point and swaps the left and right answers back (resize borders).
- *Painting.* `NTPainter` paints the own content of a mirrored control (non-client area, client area, after-children
  pass, overlay indicators) left to right into a thread scratch buffer at the device scale, reverses the pixels of
  each row of the painted area and composes them onto the surface (through the mirrored window region): a geometric
  mirror transform would shift every one-pixel stroke by a pixel. The children then paint normally at their mirrored
  places. Mirroring is **not inherited** (WS_EX_NOINHERITLAYOUT, as Windows Forms creates its mirrored windows): the
  children of a mirrored form are placed mirrored but paint left to right (they apply `RightToLeft` themselves), and the
  children of a `Panel` inside a mirrored form are not mirrored, as on Windows.
- *Text and images.* As GDI in a mirrored device context, text is not reversed: `TextRenderer`, the form chrome icon
  and `ImageList.Draw` call `NTMirror.CounterMirror`, a local reflection about the text (image) box while the graphics
  is mirrored (a flipped buffer of the painter or a `CreateGraphics` mirror transform), and the horizontal alignment
  of the text goes to the other side of its box. `Graphics.DrawString` called directly in a mirrored control draws
  mirrored glyphs, as GDI+ does in a mirrored window on Windows (owner drawing is not supported with
  RightToLeftLayout; use `TextRenderer`). The non-RTL path is unchanged: `NTMirror` checks a flag before reading the
  transform.
- *Form chrome.* `NTFormChrome` paints in the mirrored non-client area: the caption buttons are on the left and the
  icon and title on the right (classic, Windows 11, GNOME), the macOS traffic lights on the right.
- *Controls.* The managed TabControl, TreeView, ListView, MonthCalendar, DateTimePicker, ProgressBar and TrackBar
  paint and lay out left to right (their logical coordinates: `GetTabRect`, `TreeNode.Bounds`, `GetItemRect` are
  logical, as the native messages were) and the painter mirrors them. As comctl32 does (RTLSwapLeftRightArrows), the
  default key handling of a mirrored control gets the Left and Right arrows swapped (`NTKeyboard`), so they follow the
  screen; the user's `KeyDown` handlers see the real key.

**Rule for controls that implement right to left themselves** (ToolStrip, StatusStrip, DataGridView, the modern
modern controls (src/System.Windows.Forms/Modern) that follow the Wisej right-to-left rules): they never set WS_EX_LAYOUTRTL, so
the painter does not mirror them. They lay their content out from `RightToLeft` (a mirrored parent only changes where
they are placed). A control that wants the system mirroring instead adds WS_EX_LAYOUTRTL to its `CreateParams` and
paints left to right; it must not do both.

## Menus and tool strips

The ToolStrip family keeps the upstream code. What Windows did for it is replaced as follows:

- A top-level `ToolStripDropDown` (menus, context menus, dropdown buttons, overflow) is a popup: `SetVisibleCore`
  calls `NTShowPopup` with the owner toolstrip (a submenu is owned by its parent dropdown, so it is a child popup), with
  `AutoClose`/`TakesKeyboard` = `ToolStripDropDown.AutoClose` and the owner item's dropdown button excluded from
  outside clicks (the item toggles its own menu). `NTOnPopupCloseRequested` closes it with the matching
  `ToolStripDropDownCloseReason` (`ToolStripDropDown.NT.cs`).
- `ToolStripManager.ModalMenuFilter` (the menu mode) is still an `IMessageModifyAndFilter`: it redirects key messages
  to the active toolstrip by changing `Message.HWnd` (`NTKeyboard` honors a filter's redirection), exits the menu mode
  on a press outside the active toolstrip (`NTWindowManager.MouseDownAnywhere`) and when another window becomes
  active (checked on input and every 500 ms, as upstream).
- The menu key: `NTKeyboard` turns a released Alt (pressed alone), a released F10 and an unprocessed Alt+character into
  `ToolStripManager.ProcessMenuKey` (WM_SYSCOMMAND SC_KEYMENU). F10 is a system key (WM_SYSKEYDOWN) as on Windows.
  Shortcut keys go through `ContainerControl.ProcessCmdKey` -> `ToolStripManager.ProcessCmdKey`.
- WM_SETFOCUS/WM_KILLFOCUS: `NTOnSetFocus`/`NTOnKillFocus`, with `NTWindowManager.PreviousFocusedControl` for the
  control that lost the focus (restored by `ToolStrip.RestoreFocus`).
- Items are painted on the toolstrip's graphics, translated and clipped to the item (no cached item HDC).
- The StatusStrip sizing grip answers the platform hit test through `Control.NTChildHitTest` (WM_NCHITTEST of
  child controls, asked by `NTTopLevelWindow` when the window itself answers Client).
- MDI: the control box and system menu of a maximized child are managed (`NTSystemMenu`) instead of the native system
  menu; `Form.UpdateToolStrip` merges the child menus as upstream.
- **Windows 11 menus and lists** (metric `Menu.Fluent`, `NT/NTFluentMenu.cs`, the windows11 themes): the professional
  renderer draws drop-down menus on the light menu surface (`Menu.Fluent.Fill`) with rounded corners (`Menu.CornerRadius`
  8) and the light border, without the image margin gradient, and the item under the mouse or the keyboard with a
  subtle rounded fill inset from the edges (`Menu.Fluent.HotFace`, black at 6 % / white at 8 %) and its normal text
  color, like the Win32 menus of Windows 11. Combo box drop-downs and auto-complete lists get the same highlight, the
  chosen item of a combo box the accent pill (3 pixels, half the item's height, `Menu.Fluent.Pill`) at its start, as
  WinUI, and the light border. Only with the theme's colors: a custom `ProfessionalColorTable` keeps its look. The
  RichTextBox toolbar's drop-downs (block format, font, size, table) are drawn by the application's menu renderer:
  its own renderer derives from the base `ToolStripRenderer`, which paints no item highlight while `ToolStripMenuItem`
  asks for `HighlightText`, so the highlighted item was white text on the white menu. windows11-dark's
  `HighlightText` is white (black on the blue selection of list boxes was unreadable). `ListHighlightTests` checks
  that the highlighted item of menus, the toolbar drop-down, combo drop-downs and list boxes is readable and stands
  out in five themes.

![Drop-downs: the RichTextBox toolbar on Windows 11 before; the toolbar, a menu and combo drop-downs after (2x)](images/dropdown-highlight-windows11.png)

## Lists

`NTListBox` (`Controls/ListBoxes/NTListBox.cs`) replaces the native LISTBOX: strings, selection modes (single,
multiple, extended with Shift/Ctrl), caret/anchor, fixed or variable item heights, multiple columns, scrolling and its
scroll bars, keyboard (including type-ahead search) and mouse (drag selection, wheel), and the notifications
(LBN_SELCHANGE, LBN_DBLCLK, WM_MEASUREITEM, WM_VKEYTOITEM). `ListBox`/`CheckedListBox` create it with the "handle"
and keep the upstream code that sent LB_* messages. `ComboBox` uses an `NTListBox` for its list (in an `NTListPopup`
dropdown, or below the edit field for the Simple style) and an `NTTextEditor` for its edit field; `NTAutoComplete`
replaces SHAutoComplete for ComboBox and TextBox. `ListBox.UseTabStops` draws tabbed text as TabbedTextOut with the
stops of LB_SETTABSTOPS: `CustomTabOffsets` (with `UseCustomTabOffsets`) are dialog units, a quarter of the font's
average character width; one value is the distance between the stops, several are the stops, followed by the
default stops (32 dialog units).

**AutoComplete lists.** The shell sources `HistoryList`, `RecentlyUsedList`, `AllUrl` (and the URL part of
`AllSystemSources`) read the lists of `AutoCompleteHistory` (a public WinForms-NT class) instead of the shell's URL
history and MRU: the history list gets the web addresses accepted with Enter in a text box or combo box using those
sources and the pages a `WebBrowser` navigated to (http and https, one hook in `WebBrowser.NT.cs`); the recently used
list gets the files chosen in the open and save dialogs and the other text accepted in such boxes. A web address also
matches the typed text after its scheme and "www." (suggestions only: Append completes strings that start with the
text). Each list keeps the most recent entries first, at most `MaximumCount` (100); they are saved as JSON in
`<local application data>/<CompanyName>/<ProductName>/AutoCompleteHistory.json` (`FilePath`) after each change.
`Clear`, `ClearUrls` and `ClearRecentlyUsed` remove them, `Enabled = false` stops recording.

`ListView` without `AutoArrange` in the LargeIcon and SmallIcon views (and without groups, not virtual) positions its
items freely (`ListView.NT.Positions.cs`): an item gets the first free cell of the arranged grid the first time it is
laid out (so the items start arranged) and keeps its position when the control is resized; `ListViewItem.Position`
(LVM_SETITEMPOSITION / LVM_GETITEMPOSITION, the top-left corner of the item bounds in client coordinates) moves it,
the content size follows the items, painting and hit testing walk the items (the top-most, last painted, is hit
first) and the arrow keys go to the nearest item in their direction. A left-button drag of an item that no `ItemDrag`
handler takes moves the selected items (Escape puts them back). Turning `AutoArrange` on, changing the view, showing
groups and `ArrangeIcons` arrange the items again.

`ListView` keeps the upstream API and the upstream event logic; the native SysListView32 is replaced by a managed
engine (`Controls/ListView/ListView.NT*.cs`): the items live in `ListView._listViewItems` (display order) and their
state in the items (selection, check state) or in index ranges (selection of virtual items). The layout of the five
views is arithmetic (sections of equal cells: one per displayed group, or one for all the items), so the item at a
point, the rectangle of an item and the visible items are computed without walking the items: a virtual list view
with millions of items paints and scrolls in constant time (only the visible items are retrieved, with a
`CacheVirtualItems` hint). The column header is painted in the client area with the theme's `HEADER` parts (resize
and reorder by mouse, `ColumnHeader.SortGlyphDirection` is a WinForms-NT extension for the sort glyph), items with the
`LISTVIEW` parts; label editing uses a `TextBox` overlay.

## Child windows outside Controls

Some components created native child windows that are not controls of the `Controls` collection (the ErrorProvider
error window is a `NativeWindow` child of the controls' parent). `Control.NTAddChildWindow(window)`
(`NT/Hooks.ChildWindows.cs`) attaches a parentless control as such a child window: it is painted above the children
and hit-tested before them (so it gets the mouse and its own `ToolTip`), but it is not part of `Controls` (layout,
tab order, enumeration and `Controls.Count` are unchanged).

## Web views

`WebBrowser` and the `WebView2` control (`System.Windows.Forms.WebView2`, [WEBVIEW2.md](WEBVIEW2.md)) are the only
controls backed by a native view, through the same hosting (`NTWebViewSite`): `IPlatform.CreateWebView(IPlatformWindow)` returns an
`IPlatformWebView` (or `null`: no engine, the control paints a placeholder) that the control keeps on its bounds and
visible region after each layout/paint round, and again at once when the window's scale changes (the hosts convert the
logical values to native units with the scale of the moment, so the same values are given again). The engines live
outside the core, one assembly per platform loaded by reflection by the Win32 and SDL backends:
`System.Windows.Forms.WebView.Windows` (WebView2 Core API),
`System.Windows.Forms.WebView.Mac` (WKWebView through the Objective-C runtime) and
`System.Windows.Forms.WebView.Linux` (WebKitGTK 6.0 on X11; WPE WebKit 2.0 rendered offscreen on Wayland). The Android
and iOS backends host `android.webkit.WebView` and `WKWebView` themselves (`AndroidWebView`, `IOSWebView`): the native view
sits above the WinForms-NT view and leaves out the windows WinForms-NT draws above the control's window (menus, dropdowns,
tooltips; `WebViewRegion`); on Android the view lives on the main thread and the calls and events cross threads. An engine
that renders offscreen implements `IPlatformOffscreenWebView`: the control paints its frames and gives it the mouse and
keyboard input (no airspace: controls drawn over it keep their z-order). What the hosts share without native code (the
bridge preludes, the clip layout, region arithmetic, the deferred event queue, document scripts in HTML, the navigation
tracker, error mappings) is in the core (`Platform/WebViewHostSupport.cs`, `Platform/WebViewHostMobile.cs`); the headless
platform has a scriptable `HeadlessWebView` for tests. See `docs/WEBBROWSER.md`.

## Media

`MediaPlayer` (a component) and `MediaPlayerView` (a control) play audio and video through `IPlatform.MediaPlayback`
(`IPlatformMediaPlayback`, selected by `PlatformMediaPlayback`: `WINFORMS_NT_MEDIA`, the platform's, the system default).
The backends decode with the system's framework on threads of their own and publish BGRA frames
(`PlatformVideoFrame`); the player posts the notifications to the UI thread and the view draws the latest frame like an
image, so the video has no airspace. Backends: Media Foundation's Media Engine (Win32 assembly), GStreamer
(`src/Shared/Linux/Media`, in the Wayland, X11 and SDL3 assemblies), AVFoundation (`src/Shared/Apple`, in the AppKit and iOS
assemblies), `android.media.MediaPlayer` (Android), a deterministic fake (headless). See [MEDIA.md](MEDIA.md).

The optional parts of a backend are default interface members of `IPlatformMediaPlayer` (tracks and their selection,
timed text, streams through `PlatformMediaStream`, metadata, the framework's picture in picture), so that a backend
implements what its framework offers. Frames come from a `PlatformVideoFramePool` of pinned buffers that the player
draws through bitmaps over the same memory. Captions are parsed and drawn by WinForms-NT (`MediaCaptionParser`, the
view's caption layer), whatever their source. Two platform services sit next to the media backend:
`IPlatform.SystemMediaControls` (SMTC, Now Playing, MPRIS over the shared D-Bus client, MediaSession) and
`IPlatform.PictureInPicture` (the Android activity's mode; the view's own mini form elsewhere).

## Image lists

`ImageList` keeps the upstream code; its HIMAGELIST is a managed store of 32bpp ARGB bitmaps of `ImageSize`
(`ImageList.NativeImageList`). `ImageListStreamer` reads and writes the comctl32 `ImageList_Write` format (see
`ImageListStreamer.NT.cs`), so resx `ImageStream` data written by Windows can be read and data written by WinForms-NT
can be read by Windows.

## Text

`TextRenderer` reproduces GDI `DrawText` layout (padding, `&` prefixes, ellipses, alignment, word breaks) on SDM.
As in Windows Forms its methods (and those of `VisualStyleRenderer` and `ControlPaint.DrawStringDisabled`) take an
`IDeviceContext` (from SDM, implemented by `Graphics`); WinForms-NT has no HDC, so the device context must be a
`Graphics` or wrap one (`PaintEventArgs`, `DrawItemEventArgs`: `INTGraphicsProvider`), other device contexts throw
`ArgumentException` (`NTDeviceContext`). Overloads taking a `Graphics` are kept and draw the same.

**Text rendering** (`NTTextRendering`, `TextRenderingTests`, `ClearTypeTextTests`).

*ClearType.* Where the desktop uses ClearType (`IPlatformTextSmoothing`: Win32 reads `SPI_GETFONTSMOOTHING`,
`SPI_GETFONTSMOOTHINGTYPE`, `SPI_GETFONTSMOOTHINGORIENTATION` and `SPI_GETFONTSMOOTHINGCONTRAST`, again after
`WM_SETTINGCHANGE`), the theme asks for it (metric `Text.ClearType`: the windows11 themes) and the device scale is
100 %, the text of the controls is ClearType text: `TextRenderer` and the `Graphics` of paint events (controls with
`UseCompatibleTextRendering`, the default of applications that do not call `SetCompatibleTextRenderingDefault(false)`
such as the Gallery, and `Paint` handlers: GDI+ draws `SystemDefault` text with the desktop's ClearType too) use
`TextRenderingHint.ClearTypeGridFit` with SDM's subpixel rendering (`Graphics.TextSubpixelOrder` from the display's
orientation, `Graphics.TextGamma` from the ClearType contrast, 1.2 by default) and `FractionalGridFitAdvances`. SDM then
hints the TrueType glyphs vertically only (the font's instructions run for a version 40 ClearType rasterizer, the
horizontal positions of the points are kept), places them at fractional horizontal positions on whole pixel rows,
rasterizes them at three times the horizontal resolution, filters across subpixels with FreeType's default 5-tap LCD
filter (8, 77, 86, 77, 8 / 256) and blends each color channel of opaque pixels separately, with GDI's alpha correction
(`((1 - a) d^(1/g) + a s^(1/g))^g`). Pixels that are not opaque (the transparent margin of layered windows, bitmaps
with alpha), non-solid brushes and `SourceCopy` get grayscale coverage. Mirrored (right-to-left) controls, painted left
to right and flipped (`NTPainter.PaintingMirrored`), get the opposite subpixel order, so the fringes stay those of the
display. The layout and `MeasureText` do not change (the advances are those of unhinted text). At higher scales text
stays grayscale (HiDPI text is already sharp; subpixel rendering matters less there). `TextRenderer` with
`TextFormatFlags.NoClipping` now draws unclipped (`StringFormatFlags.NoClip`, as `DT_NOCLIP`): clipped to the layout
rectangle, SDM filled the glyphs crossing it from their outlines (grayscale, no glyph masks). The Win32 test
`NativeReferenceTests.ClearTypeText_NextToGdi` draws Segoe UI 9 pt with GDI's ClearType `DrawText` and with
WinForms-NT and saves both (CI screenshots: `native-text*.png`, `native-text.txt`).

![Text at 100 % (3x): unhinted grayscale (the paint events before), hinted grayscale (TextRenderer before), ClearType (after); the Selawik substitute of Segoe UI, headless](images/text-cleartype-100.png)

*Grayscale.* Otherwise `TextRenderer` draws small text (up to 16 pixels per em: Segoe UI 9 pt at 100 and 125 %) with
`TextRenderingHint.AntiAliasGridFit` and `Graphics.FractionalGridFitAdvances`: the TrueType instructions of the font run
(following its `gasp` table) and every glyph starts on a whole device pixel, baseline included, while the glyphs keep
the advances of unhinted text. Larger text, the `Graphics` of paint events and the measuring stay `AntiAlias`. Unhinted
fonts (Selawik, the fallback for Segoe UI outside Windows) draw as before.

`WINFORMS_NT_TEXT_HINT` (or the AppContext switch `System.Windows.Forms.NT.TextRenderingHint`) chooses `Auto` (the
default, above), `ClearType` (ClearType at 100 % whatever the desktop and the theme), `AntiAliasGridFit` or `Grayscale`
(never ClearType), `ClearTypeGridFit` (grayscale, hinted at whole pixels) or `AntiAlias` (unhinted).

![Hinted and unhinted text at 100 % (3x)](images/text-hinting-100.png)

*ClearType in the text boxes.* `TextBox`, `MaskedTextBox`, `RichTextBox` and the edit fields of the combo box and the
up-downs draw ClearType text under the same conditions (`NTTextEngine.ClearTypeText`). Their caret, selection and hit
testing come from their own per-character measurements, so the measurement follows the rendering: ClearType glyphs keep
the advances of unhinted text (SDM: with `FractionalGridFitAdvances` the layout places them at the nominal advances,
only their outlines are hinted, vertically), so in ClearType mode the editors measure the unhinted advances
(`TextRenderingHint.AntiAlias`) and draw each run with `ClearTypeGridFit` at those positions; in grayscale mode they keep
the hinted whole pixel advances of `AntiAliasGridFit`, as before. The host chooses the mode from the device scale of its
window and the background color, and the paint confirms it from the graphics it paints on (a change lays the text out
again). The selection is the highlight color with the HighlightText text blended per channel over it (opaque pixels);
a transparent background (or any non-opaque pixel) gets grayscale text and the hinted measurements. Tested headless at
100 % (`ClearTypeTextBoxTests`: subpixel fringes, the end caret at the end of the ink, per-channel coverage in the
selection, grayscale at 150 % and without ClearType, the transparent fallback, RichTextBox).

*Enhanced contrast.* DirectWrite boosts the coverage of text before the gamma ("enhanced contrast", 1 by default on
Windows): SDM's `Graphics.TextEnhancedContrast` does it (`a (k + 1) / (a k + 1)` per pixel or subpixel, with
DirectWrite's reduction for light text colors, so white text on dark backgrounds is not thickened). WinForms-NT applies
it at 100 % where the desktop smooths text like Windows (`NTTextSmoothing.EnhancedContrast`: Win32 reports 1 at the
default ClearType contrast of 1200, in proportion to `SPI_GETFONTSMOOTHINGCONTRAST`, for ClearType and grayscale
smoothing; other platforms report 0) and the theme asks for it (metric `Text.EnhancedContrast`, percent), for
`TextRenderer`, the `Graphics` of paint events and the text boxes. It makes stems denser: headless, DejaVu Sans 9 pt
black on white gets 18 % more ink with ClearType and 19 % more grayscale. No built-in theme asks for it (the windows11
themes did, 100): Windows Forms draws the text of its controls with GDI's `DrawText`, which has no enhanced contrast, and
next to the same application on Windows Forms all the text at 100 % looked bold. The native reference test also saves
WinForms-NT's text with it (`winforms-nt-text-enhanced-contrast.png`) and reports both ink ratios against GDI.

Measured on CI windows-latest (96 DPI, ClearType on, RGB, contrast 1200; `NativeReferenceTests`): Segoe UI 9 pt drawn by
GDI's ClearType `DrawText` and by WinForms-NT have 1558 and 1555 colored pixels, an ink ratio of 1.06 (WinForms-NT
slightly darker; without the enhanced contrast) and extents of 335 and 337 pixels; the baseline of WinForms-NT was one pixel lower (the picture below; see *Vertical placement*). The caption of a native
`WS_OVERLAPPEDWINDOW` measured through DWM is 31 pixels from the visible top to the client area with 30 pixel high caption
buttons, as WinForms-NT's. Maximized, the native client area starts 23 pixels below the work area (the 8 pixel frame
above it), as the windows11 themes' `Window.MaximizedCaptionHeight` 22 + the border row
(`Windows11Caption_Maximized_IsAsTallAsTheNativeMaximizedCaption`, written; its first CI run measures it).

*Vertical placement.* `TextRenderer` puts lines where GDI does (`NTGdiTextMetrics`): their height and ascent are GDI's
whole-pixel `tmHeight` and `tmAscent` (15 and 12 for Segoe UI 9 pt, where the design metrics give 16 and 13), from the
font's `VDMX` table, else for the stand-ins of Windows' fonts (Selawik, Liberation) from tables measured on Windows,
else rounded. `MeasureText` gives whole lines of that height, and text is centered like `DrawText` and Windows Forms do.
Fonts with a `LineHeight`, `Graphics` that are not at 96 DPI, the text boxes and `UseCompatibleTextRendering` keep the
engine's placement. `NativeReferenceTests.FontMetrics_OfGdi` compares the metrics with GDI's from 8 to 96 pixels per em.

![Segoe UI 9 pt at 100 % on Windows (4x): GDI ClearType DrawText above, WinForms-NT below](images/text-cleartype-vs-gdi.png)
![A native window (above) and a WinForms-NT form (below) on Windows, windows11-light](images/caption-native-vs-winforms-nt.png)

## GDI helpers

Ported drawing code uses `DeviceContextHdcScope`, `CreatePenScope`, `CreateBrushScope`... (`NT/GdiShim.cs`). These
are managed types with the same names that draw with SDM and reproduce GDI pixel rules. The outline of a rectangle
drawn with a solid 1 pixel pen (`ControlPaint.DrawBorderSimple`, the flat borders and focus of buttons and check boxes,
the highlight border of tool strip buttons) is drawn on whole device pixels (`NTPixelGrid.DrawFrame`), on the pixels of
the theme part frames drawn on the same rectangle. `NTClassic` implements `DrawEdge` and `DrawFrameControl` (classic 3D
visuals).

The lines of the `PropertyGrid` (between the rows, the splitter, the category separators) fill the 1 pixel band
between the rows on the device pixels whose centers are in it (`NTPixelGrid.FillSnapped`), the pixels the fills of the
rows leave: centered 1 pixel pens covered half a device pixel less at fractional scales, and a pixel row of the
background showed under some lines. The grid's edit box has a formatting rectangle that puts its text where the value
was painted (it moved one pixel right and one down when editing started).

## Threading

There is one UI thread: the thread that first creates a window or runs `Application.Run`. `Invoke`/`BeginInvoke`
queue work on `NTDispatcher`. `WindowsFormsSynchronizationContext` works as in Windows Forms.

## Dialogs

`MessageBox`, `TaskDialog`, `ThreadExceptionDialog` and the common dialogs are managed forms (`Dialogs/`); the file
dialogs and `MessageBox` show the system's own instead where the platform has one and `NativeUI.Dialogs` is `Native`
(see [NATIVE-UI.md](NATIVE-UI.md); the message box through `IPlatformSystemMessageBox`: user32's `MessageBox`,
`NSAlert`, Android's `AlertDialog`, iOS's `UIAlertController`; not with a Help button):

- **MessageBox** (`MessageBox.NT.cs`, `NTMessageBoxForm`): the Windows 10/11 layout (icon from `SystemIcons`, text
  wrapped at 400 px or wider for long texts, the gray button band, 88x26 buttons), owned by the owner or the active
  form and centered on it. Escape/close give Cancel (or OK for a lone OK button) and do nothing for Yes/No and
  Abort/Retry/Ignore; Ctrl+C copies the user32 text; the Help button and F1 raise `HelpRequested` on the owner (and
  `Help.ShowHelp` for the help-file overloads, through `MessageBox.HelpInfo`). The theme chrome metrics choose the
  arrangement (`NTDialogs.Style`): classic (one gray surface, centered buttons), macOS (default button rightmost) and
  GNOME (centered text, buttons sharing the width).
- **TaskDialog**: the upstream `TaskDialogPage`/controls are kept; `TaskDialog.cs` is managed and raises the
  notifications of the native dialog (Created, button Click, radio/verification/expander changes, Help, LinkClicked,
  Destroyed, navigation) from `NTTaskDialogForm` (content area, command links, button band, footnote).
- **Common dialogs**: `CommonDialog.ShowDialog` calls `RunDialog(owner handle)`; the built-in dialogs show
  `NTFileDialogForm` (Open/Save/folder picker: places TreeView, ListView folder contents with the Explorer view
  modes (Details, Large icons, List, Tiles), path box with
  completion, back/up/new folder, file types), `NTColorDialogForm` and `NTFontDialogForm`. The validation and prompts
  of comdlg32 (CheckFileExists/PathExists, AddExtension, OverwritePrompt, CreatePrompt) run before `FileOk`. The
  system dialogs of the desktop platforms (`IPlatformSystemFileDialogs` on the platform): comdlg32's Open and Save
  dialogs and the shell's `IFileOpenDialog` folder picker (Win32), `NSOpenPanel`/`NSSavePanel` (macOS), the XDG
  desktop portal's `FileChooser` over D-Bus (X11, Wayland, SDL on Linux; `src/Shared/Linux/Session/PortalFileDialogs.cs`).
  While one is open the application's windows are disabled and a modal loop keeps them painting; when it cannot be
  shown (no portal, no single-threaded apartment for the folder picker) WinForms-NT's dialog is shown.
- **Unhandled exceptions**: with no `ThreadException` handler, `UnhandledExceptionMode.Automatic`/`CatchException`
  show the `ThreadExceptionDialog` (not on the headless platform, where the exception propagates).
- **Phones**: on a screen narrower than 600 px the message box and task dialog are a card over a scrim (the window
  covers the screen with a transparent surface), the file dialog is full screen without the places pane, the font
  and color dialogs stack their parts.
- **Printing** (`Printing/`, see `docs/PRINTING.md`): `System.Drawing.Printing` comes from SDM (the System.Drawing.Common
  API with native backends: the Windows spooler, CUPS). `NTPrintingBackend` wraps the SDM backend and adds the Print to PDF
  and Save as Images virtual printers. `PrintPreviewControl`/`PrintPreviewDialog` are the upstream ones on the pages of
  `PreviewPrintController`; `PrintDialog` and `PageSetupDialog` show `NTPrintDialogForm` (printer, properties, range,
  copies, collate) and `NTPageSetupDialogForm` (page diagram, paper, orientation, margins, printer); the status dialog
  of `PrintControllerWithStatusDialog` runs on the UI thread. The virtual printers ask for their file with a
  `SaveFileDialog` (`NTPrinting`).

## Notification area

`NotifyIcon` uses the optional `IPlatform.NotifyIcons` capability (`IPlatformNotifyIcons`; default `null`: the
component is inert, its properties keep their values). The Win32 backend uses `Shell_NotifyIcon` (native popup menu
for the `ContextMenuStrip` items). The SDL backend implements it with the SDL tray API
(`SdlTray`: icon, tooltip, left/right/middle click callbacks with SDL 3.4, the `ContextMenuStrip` items as a native
tray menu whose entries call `PerformClick`). The X11 backend publishes a StatusNotifierItem with a dbusmenu, or docks
in the XEmbed tray (see X11 backend). Click and double click are raised in the Windows order (double clicks
are detected with `SystemInformation.DoubleClickTime`). Balloon tips are a managed toast (`NTBalloonToast`) in the
bottom right corner of the primary working area.

## Compatibility surface

Types that only exist for native windows keep their public API: `NativeWindow` (identifiers from the control
handle sequence, `FromHandle`, `OnHandleChange`; no message is ever delivered), `Message`, `CreateParams`, the
`WndProc`/`CreateParams`/`DefWndProc` overrides of the controls (call the base), `AxHost` (obsolete WFNT0001; the
constructor throws `PlatformNotSupportedException`, the OLE color/date helpers work), `ImeContext` (per-control state
only), the Com2Interop interfaces. The unsupported .NET Framework controls (`DataGrid`, `ToolBar`, `StatusBar`,
`Menu`/`MainMenu`/`ContextMenu`/`MenuItem`...) are the upstream files of `Controls/Unsupported`, unchanged.
`SendKeys` parses the Windows syntax and delivers the keys to the active window through the keyboard pipeline
(`Control.ModifierKeys` includes the modifiers of the key being sent).

**Compiled applications.** Because the public API matches Microsoft's member for member (checked against the
reference assemblies by `tools/binary-compat/apidiff.sh`), a Windows Forms application compiled for Windows binds to
this assembly unchanged. `tools/winforms-nt` loads such an application into its own `AssemblyLoadContext` with
System.Windows.Forms, SDM and generated facades for the other assembly names (`System.Drawing.Common` forwards to
SDM's types): [docs/BINARY-COMPAT.md](BINARY-COMPAT.md); the tool for users is described in
[docs/RUNNER.md](RUNNER.md). The main assembly is not signed and keeps its version for
that: a load context does not compare public key tokens or versions. `Application.ExecutablePath` reads the AppContext
data `System.Windows.Forms.ExecutablePath` first, for such a host.

## Text editing engines

`TextBoxBase` hosts an editing engine, `NTTextEngine` (`Controls/TextBox/NTTextEngine.cs`), in place of the EDIT and
RichEdit windows: text, selection, clipboard, undo, lines and coordinates, scrolling, painting, keyboard, mouse and IME
input. `NTTextEditor` is the plain text engine (TextBox, MaskedTextBox; vertical scrolling in lines), `NTRichTextEditor`
the rich text engine of RichTextBox (a document of paragraphs and formatted runs, vertical scrolling in pixels), see
[RICHTEXTBOX.md](RICHTEXTBOX.md). The combo box keeps its own `NTTextEditor` for its edit field.

**Edit menu** (`NTEditContextMenu`). The same menu as the text boxes of WPF NT and MAUI NT, on every backend: a
right click, a long press or Shift+F10 in a TextBox, MaskedTextBox, RichTextBox, the edit fields of ComboBox (DropDown
and Simple styles), of the up-downs, of a DataGridView cell and of a ToolStripTextBox shows Undo, Cut, Copy, Paste,
Delete and Select All with their shortcut keys (localized resource strings), enabled as Windows enables them (Undo with
something to undo and not read-only; Cut and Copy with a selection and not in a password box; Paste with text on the
clipboard and not read-only; Delete with a selection; Select All unless all the text is selected). As TextBoxBase's
WM_CONTEXTMENU: the control's own ContextMenuStrip comes first, a parent's is never shown, `ShortcutsEnabled = false`
shows nothing. On Android and iOS a long press keeps the system's selection and edit menu while
`NativeUI.TextSelection` is `Native`. In the browser, Paste reads the system's clipboard first (`INTClipboardRefresh`;
the browser may ask once).

**PRIMARY selection** (X11, Wayland, and SDL3 with its x11 or wayland driver: `IPlatformPrimarySelection`, `NTPrimarySelection`).
As GTK entries do it: a focused text box (TextBox, MaskedTextBox, RichTextBox, the edit fields of ComboBox and of the
up-downs) owns PRIMARY with its selected text whenever the selection changes, once at the end of a mouse selection
(never for a password; selecting all on focus counts, as in GTK); PRIMARY keeps the last selection when the selection
collapses (as Firefox and terminals). A middle click pastes PRIMARY at the click point as typed text (casing, length
limit, the first line in a single-line box, MaskedTextBox's mask; one undo step): the text box takes the focus without
selecting all its text, a click inside its selection replaces the selection, a read-only text box beeps and keeps its
text, a disabled one ignores the click. Platforms without PRIMARY (Windows, macOS, mobile, headless by default) keep the
middle button as before. Verified on Xvfb with xsel and xclip for both backends (tests/X11Interop/run.sh,
`PrimarySelectionTests`).
