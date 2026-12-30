# Animations

CSS-style animations for controls and top-level windows (namespace `System.Windows.Forms.Animation` in
`System.Windows.Forms`). An animation is the equivalent of a CSS `@keyframes` rule with the `animation-*` properties; it
plays on any control, a form, a menu or a tooltip, and the built-in windows of the themes open with the animations of
their platform.

```csharp
using System.Windows.Forms.Animation;

panel.Animate("fade-in 300ms ease-out");                 // the CSS animation shorthand
panel.Animate("fade-in 200ms, slide-in-up 300ms 100ms"); // its list form: played together
button.Animate(Animations.Shake);                          // a preset
await card.Animate(Animations.ZoomIn with { Delay = TimeSpan.FromMilliseconds(100) }).Completion;
sidebar.AnimateTo("Width", 0, TimeSpan.FromMilliseconds(250));   // a transition through the layout
form.Animate("slide-in-up-subtle 200ms");                  // a top-level window: the native window moves and fades
```

![The animations page of the Gallery](images/animations/gallery-page.png)

## API

| Type | What it is |
|---|---|
| `Animation` | Immutable record (like `@keyframes` + `animation-*`): `Name`, `Keyframes` (sorted by offset), `Duration` (300 ms by default), `Delay` (negative starts part-way), `Easing` (`Ease` by default), `IterationCount` (double, `double.PositiveInfinity` is `infinite`, fractions allowed), `Direction` (`Normal`, `Reverse`, `Alternate`, `AlternateReverse`), `FillMode` (`None`, `Forwards`, `Backwards`, `Both`), `Composition` (`Replace`, `Add`, `Accumulate`: CSS `animation-composition`). `Parse(css)`/`TryParse` read the shorthand of one animation, `ParseList(css)`/`TryParseList` its comma-separated list form; `ParseKeyframes(css)` reads a `@keyframes` rule and registers it; `Register`/`Find` manage the names. Variants with `with { ... }`. |
| `Keyframe` | `Offset` (0 to 1) and optional values: `Opacity`, `Translate` (logical pixels), `TranslateRelative` (fraction of the control's size: `translateX(-100%)`), `Scale` (`SizeF`), `Rotate` (degrees, clockwise), `Origin` (relative, default 0.5/0.5), `BackColor`, `ForeColor`, `Clip` (the visible part, relative: `(0, 0, 0.5, 1)` is the left half), `WidthFactor`/`HeightFactor` (fractions of the base size, through the layout) and `Easing` (to the next keyframe). |
| `Easing` | `Linear`, `Ease`, `EaseIn`, `EaseOut`, `EaseInOut` (the CSS cubic Béziers), `CubicBezier(x1, y1, x2, y2)` (solved x→t with Newton's method then bisection, like browsers: within 1e-6 of WebKit/Chromium), `Steps(n, StepPosition)` (`JumpStart`, `JumpEnd`, `JumpNone`, `JumpBoth`), and the extension `Spring(stiffness, damping)` (a damped spring normalized to the duration, ends at exactly 1). `Parse` reads the CSS names, `cubic-bezier()`, `steps()`, `step-start`/`step-end` and `spring()`. |
| `AnimationHandle` | Returned by `Animate`/`AnimateTo`: `State` (`Pending`, `Running`, `Paused`, `Finished`, `Canceled`), `Completion` (a `Task`: completed when it finishes, canceled when it is canceled, like the CSS `finished` promise), `Completed` event, `Pause`/`Resume`/`Cancel`/`Finish`, `PlaybackRate`, `CurrentTime`. |
| `ControlAnimationExtensions` | `control.Animate(Animation)`, `control.Animate(IEnumerable<Animation>)` (a list played together, one handle), `control.Animate(string css)` (one animation or a list), `control.StopAnimations()` (cancels everything, including values held by finished animations), `control.GetAnimations()`, `control.AnimateTo(property, value, duration, easing)` and `control.AnimateTo<T>(getter, setter, value, duration, interpolate, easing, key)`. |
| `Animations` | The presets (below), `Animations.All`, `SlideIn/SlideOut(direction, subtle)`, `Wipe(direction)`, `ThemeColor("Accent")` (a theme palette color as a keyframe color). |
| `Animator` | Component and `IExtenderProvider` (like `ToolTip`; in the toolbox, the extender properties appear in the designer): `ShowAnimation`, `HideAnimation`, `HoverAnimation`, `ClickAnimation` (CSS strings), `Enabled`. |
| `AnimationSettings` | `ReduceMotion` (override: `true`, `false`, `null` = the system), `IsReducedMotion`, `ThemeAnimationsEnabled`. |

Several animations can play on one control: as in CSS, a later animation overrides the properties of an earlier one,
or adds to them with `Composition = Add` (translations and rotations summed, scales multiplied as appended transforms,
opacities and size factors summed; `Accumulate` sums scales as `a + b - 1`; colors, clip and origin are always
replaced). A list (`"fade-in 200ms, slide-in-up 300ms 100ms"`, or `Animate(IEnumerable<Animation>)`) plays its
animations together under one handle, each on its own timeline (its delay, duration, iterations and fill), composed in
list order like separate animations; the handle finishes when the last one ends, and a list holds the end values of its
animations that have a forwards fill. The composition of the first animation of a list applies to the list over earlier
animations of the control.
A new animation drops the finished animations that hold only properties it sets (a held fade-out is replaced by a
fade-in). All of this must be used on the UI thread.

### AnimateTo

`AnimateTo` changes a property through its setter at every frame, so the layout follows (docked siblings move, a
`FlowLayoutPanel` reflows). The properties are a fixed table, without reflection (trimming and AOT safe): `Width`,
`Height`, `Left`, `Top`, `Location`, `Size`, `ClientSize`, `Bounds`, `Padding`, `Margin`, `BackColor`, `ForeColor`,
and `Opacity` of a `Form` or a `ToolStripDropDown`. The value must have the type of the property (numbers are
converted for `int` properties). A transition of the same property in progress is replaced and the new one starts
where the property is (CSS transitions). A canceled transition leaves the property where it is. Other properties use
the generic overload with a getter, a setter and an interpolation function.

### Animator

```csharp
Animator animator = new(components);
animator.SetShowAnimation(detailsPanel, "fade-in 200ms");
animator.SetHideAnimation(detailsPanel, "fade-out 150ms");
animator.SetHoverAnimation(helpButton, "pulse");
animator.SetClickAnimation(loginButton, "shake 400ms");
animator.SetShowAnimation(this, "zoom-in");     // a form: its first frame is already animated
animator.SetHideAnimation(this, "fade-out");    // Close() waits for it
```

- `ShowAnimation` plays when the control becomes visible (`Visible = true`, and when its parent form is shown). For a
  top-level form it starts before the native window is shown, so the first frame is animated.
- `HideAnimation` delays the real hide: `Visible = false`, `Form.Hide()` and `Form.Close()` (after `FormClosing`, which
  is raised once; `FormClosed` and the disposal come when the animation completes; a second `Close()` meanwhile does
  nothing). Modal dialogs close at once. `Visible` stays `true` while the animation plays.
- `HoverAnimation` plays on `MouseEnter`; an infinite one stops on `MouseLeave`. `ClickAnimation` plays on `Click`.
- An empty string plays nothing; an invalid string is ignored at run time.

## Presets

![Entrances: 0, 25, 50, 75 and 100 % of the duration](images/animations/entrances.png)

![Exits](images/animations/exits.png)

![Attention seekers](images/animations/attention.png)

| CSS name | Property of `Animations` | Keyframes | Timing |
|---|---|---|---|
| `fade-in` / `fade-out` | `FadeIn` / `FadeOut` | opacity 0 → 1 / 1 → 0 | 200 ms, ease-out / ease-in, fade-out holds the end |
| `slide-in-left/right/up/down` | `SlideInLeft`... | translate by the control's own size (`translateX(-100%)`...) → 0 | 300 ms, Fluent decelerate `cubic-bezier(0.1, 0.9, 0.2, 1)` |
| `slide-in-*-subtle` | `SlideIn(direction, subtle: true)` | translate by 24 px → 0 and opacity 0 → 1 | 200 ms, decelerate |
| `slide-out-left/right/up/down` | `SlideOutLeft`... | 0 → the control's own size | 250 ms, Fluent accelerate `cubic-bezier(0.7, 0, 1, 0.5)`, holds the end |
| `slide-out-*-subtle` | `SlideOut(direction, subtle: true)` | 0 → 24 px and opacity 1 → 0 | 150 ms, accelerate, holds the end |
| `zoom-in` / `zoom-out` | `ZoomIn` / `ZoomOut` | scale 0.85 → 1 with opacity 0 → 1 / the reverse | 167 ms decelerate / 150 ms accelerate (holds) |
| `pop-in` | `PopIn` | scale 0.5 → 1 with opacity 0 → 1 | 400 ms, `spring(300, 20)`: overshoots to about 1.05 |
| `bounce` | `Bounce` | translateY 0, -30, -15, -4 px (animate.css keyframes and curves) | 1 s |
| `shake` | `Shake` | translateX ±10 px, five times | 500 ms, ease-in-out |
| `pulse` | `Pulse` | scale 1 → 1.05 → 1 | 1 s, ease-in-out, infinite |
| `spin` | `Spin` | rotate 0 → 360° | 1 s, linear, infinite |
| `flash` | `Flash` | back color → the theme's `Accent` at 50 % → back | 600 ms, ease-in-out |
| `highlight` | `Highlight` | back color from the theme's `AccentLight` → its own | 1 s, ease-out |
| `wipe-left/right/up/down` | `WipeLeft`..., `Wipe(direction)` | clip growing from the opposite edge | 300 ms, ease-in-out |
| `slide-in-start/end`, `slide-out-start/end` (and `-subtle`), `wipe-start/end` | `SlideInStart`, `SlideInEnd`, `SlideOutStart`, `SlideOutEnd`, `WipeStart`, `WipeEnd`, `SlideIn(SlideDirection.Start, subtle)`... | the left/right ones, flow-relative (`FlowRelative`): start is the left side, the right side in right-to-left text | as the left/right ones |
| `reveal` | `Reveal` | clip from the center outwards with opacity 0 → 1 | 300 ms, decelerate |
| `collapse` / `expand` | `Collapse` / `Expand` | height factor 1 → 0 / 0 → 1, through the layout | 250 ms, ease-in-out, holds the end; `expand` restores the height the control had before `collapse` |

Slides follow the animate.css names: `slide-in-left` enters from the left, `slide-in-up` moves up (enters from
below), `slide-out-left` leaves to the left. The `start`/`end` presets are the logical sides of CSS (`inline-start`,
`inline-end`), see Right to left below.

## CSS syntax

**Shorthand** (`Animation.Parse`, `Animate(string)`, `Animator`, themes): one animation, the tokens in any order (a
comma-separated list of them is read by `Animation.ParseList`, and played together by `Animate(string)`, `Animator`
and the themes):

- a name: a preset, a name registered with `Animation.Register` or `Animation.ParseKeyframes` (required);
- times `300ms`, `.3s`: the first is the duration, the second the delay;
- an easing function: `linear`, `ease`, `ease-in`, `ease-out`, `ease-in-out`, `step-start`, `step-end`,
  `cubic-bezier(x1, y1, x2, y2)`, `steps(n[, jump-start|jump-end|jump-none|jump-both|start|end])`,
  `spring([stiffness[, damping]])`;
- an iteration count: a number or `infinite`;
- a direction: `normal`, `reverse`, `alternate`, `alternate-reverse`;
- a fill mode: `none`, `forwards`, `backwards`, `both`;
- `running`/`paused` are accepted and ignored;
- `replace`, `add`, `accumulate`: the composition (a WinForms-NT extension: CSS has no composition in the shorthand).

Values not given keep those of the named animation (`"fade-out"` keeps its forwards fill).

**Keyframes** (`Animation.ParseKeyframes`):

```css
@keyframes wobble {
  from { transform: none; }
  15%  { transform: translateX(-25%) rotate(-5deg); animation-timing-function: ease-in; }
  60%, 80% { opacity: .5; background-color: #ff000080; }
  to   { transform: translate(0, 0) scale(1); clip-path: inset(0 0 0 0); }
}
```

Selectors: `from`, `to`, percentages, comma-separated lists. Properties: `opacity`; `transform` with `translate()`,
`translateX()`, `translateY()` (px or % of the control), `scale()`, `scaleX()`, `scaleY()`, `rotate()` (`deg`, `rad`,
`grad`, `turn`), `none`; the individual `translate`, `scale`, `rotate`; `transform-origin` (percentages and
`left`/`center`/`right`/`top`/`bottom`); `background-color` (or `background`) and `color` (`#rgb`, `#rgba`, `#rrggbb`,
`#rrggbbaa`, `rgb()`, `rgba()`, named and system colors, `transparent`, `accent`, `theme(PaletteName)`); `clip-path:
inset()` in percentages; `width` and `height` in percentages (factors of the base size, through the layout);
`animation-timing-function`. Other properties are an error. Comments are allowed.

Timing follows CSS Animations Level 1 and the Web Animations timing model: the delay, the iteration count (fractional
counts end part-way), the directions, the fill modes (`backwards` applies the first frame during the delay,
`forwards` keeps the last one, which for an even number of `alternate` iterations is the 0 % keyframe), keyframes
without a value of a property interpolate between the neighbors that have one, with the control's own value standing in
for a missing 0 % or 100 % keyframe, and each interval uses the easing of the keyframe that starts it.

## Technique

**Visual properties do not change the layout.** Opacity, translation, scale, rotation and clip change how a control is
composed on the screen, not its bounds. When a control starts such an animation it gets an `NTControlVisual`
(`Animation/NTControlVisual.cs`): the values of its animations composed (later animations override earlier ones) and,
while an animation runs, an offscreen layer. `NTPainter` (`NT/NTPainter.Animation.cs`) paints the animated control at
its place in the z-order (after its parent and the siblings below it, before the siblings above it):

- **Layer.** The control's subtree is painted once into a 32-bit bitmap at the device scale of the window (like the
  scroll layer of `NTScrollLayer`), then only where it is invalidated. Each frame composes the layer into the back
  buffer through a parallelogram (the transform: translate, then scale and rotate around the origin), with an
  `ImageAttributes` color matrix for the opacity, and the clip as the source rectangle. A whole-pixel translation is
  composed pixel for pixel (nearest neighbor), so a slide is exactly the control drawn at the moved position; scale and
  rotation are filtered (bilinear).
- **Dirty rectangles.** A frame invalidates the old and the new transformed bounds only (clipped by the ancestors, one
  pixel larger around filtered edges); the window paints them as usual, so the siblings and the parent are repainted
  there and nowhere else.
- **Invalidations inside the animated subtree** (`Control.Invalidate` of a child, a text change) mark the layer invalid
  there and invalidate where that area is drawn now (`NTControlVisual.MapInvalidation`, through every animated
  ancestor).
- **Held values.** When an animation ends with a forwards fill, the layer is released; a held transform is applied to
  the normal painting (the graphics is transformed, no bitmap). A held partial opacity or clip keeps the layer; a held
  opacity of 0 paints nothing.
- **Hit testing** uses the inverse transforms of the animated ancestors, as in CSS: a click lands on the control where it
  is drawn, mouse coordinates are in its untransformed client coordinates, and a control held at opacity 0 gets no input.
  `WindowFromPoint`-style checks (a button's click on mouse up) map through the transforms too.
- **Scrolling.** While an animation runs in a window, scrolling repaints instead of moving pixels, and the scroll layer
  of the window is released when an animation starts (its frames would not be told about the animation). Without
  animations nothing changes (the `ScrollLayer*`, `ScrollPixels*` and `Fling*` tests are unchanged).

**Right to left.** A mirrored container (`IsMirrored`: `RightToLeft = Yes` with `RightToLeftLayout`) has an x axis
that runs from the right, and the transforms of its children follow it: the x translation is negated, the rotation
reversed and the origin and the clip reflected (`translateX(20px)` moves 20 px to the left on the screen, as `Left`
grows to the left). The mirroring is per animation, before the animations are composed, and hit testing maps clicks
through the same mirrored transform. A flow-relative animation (`Animation.FlowRelative`: the `start`/`end`
presets) is written for left-to-right text and mirrored whenever the control's text runs from the right
(`RightToLeft = Yes`, mirrored container or not), like the CSS logical directions in `dir=rtl`; a form's own window
animation follows the same rule (physical ones are not mirrored, flow-relative ones are with `RightToLeft = Yes`).

**Native child views.** A web view of `WebBrowser` or `WebView2` on WebView2, WKWebView, WebKitGTK (X11) or the
Android and iOS system web views is a native view over the window ("airspace"): it cannot be composed into a layer,
scaled or faded. While the control or one of its ancestors is composed with a transform, an opacity or a clip, or its
window presents a scale or a rotation, the site of the view (`NTWebViewSite`) asks the engine for a picture
(`IPlatformWebView.CaptureAsync`, before hiding it), hides the native view and paints the picture where the control
paints (so the layer composes it like any other content); until the picture arrives, the last one taken (an earlier
animation) or the background is painted. When the animation ends the native view is shown again, live, at its place.
The opacity and the translation of a top-level window apply to its native children too: they stay live then.
Offscreen engines (WebKitGTK on Linux, `IPlatformOffscreenWebView`) are painted by the control and follow every animation;
`MediaPlayerView` draws the decoded frames itself on every backend, so video follows the transforms too.

**Colors, sizes and AnimateTo** go through the properties of the control at every frame (`BackColor`, `ForeColor`,
`Width`/`Height` for the factors). At the end (without a forwards fill) or on cancel, the property gets back its own
value: an inherited color is inherited again, a collapsed control gets its height back.

**The clock** (`NTAnimationClock`) ticks every running animation once per display frame on the UI thread, with the
time of the frame: a late frame catches up (the values come from the time, not from the number of frames), and nothing
is requested while nothing animates. It asks the platform for frames through `IPlatform.FrameClock`
(`IPlatformFrameClock.RequestFrame`); without one, a dispatcher timer of 16 ms drives it. Frame times are on the
`Stopwatch` clock; a frame time more than a second away from it is replaced by the current time. The platforms build
their clocks from three helpers of `System.Windows.Forms.Platform`: `ThreadFrameClock` (a thread blocked on a vertical
blank wait, Win32's `DwmFlush`), `PacedFrameClock` (a thread that delivers the frames on a grid of the display's
refresh interval, aligned to the last known vertical blank, with the grid time as the frame time) and
`DisplayLinkFrameClock` (a native refresh callback, started while frames are requested and stopped after 8 idle
refreshes; when it does not answer within 4 refresh intervals the frame goes through its `PacedFrameClock` fallback,
and after 3 misses in a row the source is given up).

**Top-level windows** (forms, menus, drop-downs, tooltips) have no parent to be composed in; their window does it
(`NTTopLevelWindow.SetAnimationPresentation`):

- opacity: the native window opacity (`IPlatformWindow.Opacity`, times the form's own `Opacity`): Win32 layered alpha,
  macOS `alphaValue`, X11 `_NET_WM_WINDOW_OPACITY`, SDL `SDL_SetWindowOpacity`, the alpha of the window's bitmap on
  Android and iOS;
- translation: the native window moves (`IPlatformWindow.Bounds`) without moving the form: `Form.Bounds` stays, and a
  move reported by the platform during the animation is corrected by the offset;
- scale and rotation: the surface is presented transformed inside the window, on a transparent background
  (`PresentTransformed`), for windows with per-pixel alpha (`PlatformWindowOptions.Transparent`: forms with a border,
  rounded menus, regions); other windows show the opacity and the translation only. The whole surface is presented at
  each frame (about 10 ms for a 1000×700 form at scale 1, 23 ms at scale 2, headless).

On Android and iOS forms are bitmaps of one view composed by the backend, so the same path applies (window opacity
and position, presented transform).

## Themes

A theme defines the animations of the built-in windows in an `"animations"` section (CSS shorthands or `"none"`), see
docs/THEMES.md (Animations): `Form.Show` (a top-level form, not MDI children), `Menu.Open` (menus and context menus),
`Dropdown.Open` (other drop-downs: combo box lists, date pickers, autocomplete, property grid drop-downs) and
`ToolTip.Show`, and when they close, `Form.Close`, `Menu.Close`, `Dropdown.Close` and `ToolTip.Hide` (below). An
`Animator` `ShowAnimation` of the control wins over the theme. `AnimationSettings.ThemeAnimationsEnabled = false` turns
the theme animations off.

The theme animations are written for a popup that opens below and to the right of what it opens from. A popup that
opened the other way plays them mirrored (`NTThemeAnimations.Orient`): upwards (a menu of a menu bar at the bottom of
the screen, `Show(point, ToolStripDropDownDirection.AboveRight)`, a combo box list without room below) mirrors the
vertical axis, so `slide-in-down-subtle` slides up; leftwards (a submenu without room on the right, right-to-left
menus) mirrors the horizontal axis. The direction comes from the popup's bounds and its anchor: the owner item of a
drop-down, the point a context menu was shown at, or the control that owns the popup (combo box, date picker,
autocomplete); the popup opened upwards when its middle is above the anchor, leftwards when its middle is left of it.

**Closing: the ghost.** The theme also names the animations of windows that go away: `Form.Close` (a top-level form
closed or hidden), `Menu.Close`, `Dropdown.Close` and `ToolTip.Hide`. Closing stays synchronous: `Close()` raises
`FormClosing` and `FormClosed` and disposes the form as without animations, `Hide()` and a menu's `Close()` hide the
window at once. Just before the real window is hidden or destroyed, its last frame is captured (the invalid areas
painted, then a copy of the surface) and a ghost (`NTGhostWindow`) takes its place: a borderless top-level platform
window of the tooltip kind, owned by no window, with per-pixel alpha, at the same place, showing the frame pixel for
pixel. It takes no input (Win32 `WS_EX_TRANSPARENT`, macOS `ignoresMouseEvents`, X11 an empty input shape, skipped by
the hit testing of Android and iOS; on SDL3 it is a not focusable utility window, which still receives the clicks that
land on it while it plays), is never activated, has no task bar button and is not in `Application.OpenForms`. It plays
the close animation (opacity, translation, scale and rotation as any top-level window, with the form's `Opacity` as its
base) and disposes itself when it ends. On Android and iOS, where the windows are layers composed by the backend in
one surface view, the ghost is an overlay layer of that surface. No ghost plays with reduce motion, with the theme
animations off, for a minimized form, for MDI children, for an infinite animation, or when the control has an
`Animator` `HideAnimation` (which delays the real hide instead). The ghost of a menu that opened upwards plays the
mirrored animation, like its opening.

**The system's own animations.** While WinForms-NT animates a window, the platform must not animate it too
(`IPlatformWindow.SystemTransitionsEnabled`; Win32: `DWMWA_TRANSITIONS_FORCEDISABLED`, since the forms with the managed
chrome have `WS_CAPTION` and DWM animates their show, hide and destroy as well as their minimize and restore). They are
off during a show animation (on again when it ends, so that minimize and restore keep their animation) and when a ghost
replaces the window that closes; a window shown or closed without an animation of WinForms-NT keeps the system's.
Before, closing a form or a modal dialog played both: the ghost shrank while DWM faded the real window out behind it,
and the window seemed to come back before going away.

## Platforms

| Platform | Frame clock | Reduce motion | Window animations |
|---|---|---|---|
| Win32 | a thread paced by `DwmFlush` (one frame per DWM composition), 16 ms sleeps when DWM does not answer | `SPI_GETCLIENTAREAANIMATION` ("Animation effects" off) | layered alpha, `SetWindowPos`, transformed presents on layered windows; the DWM transitions of the window off while WinForms-NT animates it |
| macOS (AppKit) | a CVDisplayLink of the active displays (`MacFrameClock`): its output callback delivers each refresh with the host time the frame will be shown (mach absolute time scaled by `mach_timebase_info`, the `Stopwatch` clock); started while frames are requested, stopped from a pool thread when idle (`CVDisplayLinkStop` waits for the callback); a `PacedFrameClock` at `NSScreen.maximumFramesPerSecond` (then the link's nominal period) when the link cannot start or does not call back | `NSWorkspace.accessibilityDisplayShouldReduceMotion` | `alphaValue`, frame moves, transformed presents (the windows have per-pixel alpha) |
| X11 | the Present extension (`X11FrameClock`): `PresentNotifyMSC` on a mapped window of the application, answered by `PresentCompleteNotify` at the next vertical blank of its monitor (its UST as the frame time), through XCB on the Xlib connection (libX11-xcb, libxcb-present; a wire-to-cookie converter registered for the opcode); without Present (or `WINFORMS_NT_X11_PRESENT=0`), without a mapped window or when the server stops answering, a `PacedFrameClock` at the refresh rate of the RandR mode (the fastest active CRTC: dot clock / (htotal × vtotal), interlace and double scan applied) | GNOME's `enable-animations` through the desktop portal, else XSETTINGS `Gtk/EnableAnimations` | `_NET_WM_WINDOW_OPACITY` (with a compositor), moves, transformed presents with an ARGB visual |
| SDL3 | `PacedFrameClock` at the refresh rate of the primary display (`SDL_GetCurrentDisplayMode`, the exact numerator/denominator when SDL gives them, updated on display events); SDL has no vertical blank callback | Windows `SPI_GETCLIENTAREAANIMATION`, macOS `accessibilityDisplayShouldReduceMotion`, Linux and FreeBSD the desktop portal (`LinuxMotionSettings` in src/Shared/Linux: GNOME's `enable-animations`, KDE's `AnimationDurationFactor` 0; read in the background with the managed D-Bus client, followed through `SettingChanged`) | `SDL_SetWindowOpacity`, moves, transformed presents on transparent windows |
| Android | Choreographer frame callbacks | `Settings.Global.ANIMATOR_DURATION_SCALE` = 0 ("Remove animations") | window bitmap alpha and position, transformed presents |
| iOS | `CADisplayLink` (paused when idle) | `UIAccessibility.IsReduceMotionEnabled` | layer opacity and position, transformed presents |
| Headless | none (timer), or `HeadlessPlatform.AnimationClock` = `HeadlessFrameClock` (manual: `Advance`, `Jump`, `Frame`) | `HeadlessPlatform.PrefersReducedMotion`, `true` by default (screenshots and tests see final states) | records `HeadlessWindow.OpacityHistory` and `BoundsHistory`; `Surface` is the presented (transformed) frame |

## Reduce motion

Animations jump to their end and complete at once (the handle is already `Finished` when `Animate` returns; held values
are applied; a `HideAnimation` hides at once) when `AnimationSettings.ReduceMotion` is `true`, or, when it is `null`
(the default), with the environment variable `WINFORMS_NT_ANIMATIONS=0`, the AppContext switch
`System.Windows.Forms.Animations.Disabled`, `SystemInformation.UIEffectsEnabled` false, or the platform's reduce
motion setting (table above). Theme animations are not started at all then.

## Gallery

The Animations page (`samples/Gallery.Android/AnimationsPage.cs`, shared by the three galleries): a tile per preset
(click or tap to play it; infinite ones toggle, exits come back after they end), a custom `@keyframes` animation
(`wobble`), a sidebar collapsed and expanded with `AnimateTo("Width")`, an `Animator` with hover and click animations,
a form shown with zoom-in and closed with fade-out (on phones, a page that slides in and out), and the reduce motion and
theme animation switches. Desktop: the "Animations..." button, File > Animations, or `Gallery --animations`; Android
and iOS: "Animations ›" or the link `winformsnt://gallery/animations`.

## Tests

`tests/System.Windows.Forms.Tests`: `AnimationModelTests` (easing curves against browser values, steps, spring, the
timing model with delays, fill modes, directions and fractional iterations, keyframe interpolation with missing
values and per-keyframe easing, the shorthand and `@keyframes` parsers), `AnimationTests` (handles: pause, resume,
rate, cancel, finish, completion; late frames; a translated frame equal to the control moved; opacity equal to the
blend; scale and rotation equal to the reference composite; the dirty area of a frame; invalidation inside the layer;
hit testing and mouse coordinates through the transform; held transforms without a layer; colors through the
properties and inherited colors restored; `AnimateTo` and collapse/expand through the layout; reduce motion; form
opacity, translation and transformed presents; no frames when idle), `AnimatorTests` (extender properties, show, hide,
form close, hover and click, the theme animations of every theme, menus and forms), `AnimationGalleryTests` (the
Gallery page and the frame strips of this document), `X11BackendTests` (XSETTINGS `Gtk/EnableAnimations`),
`X11BackendTests` (RandR mode refresh rates, the Present wire event), tests/X11Interop/run.sh `frames` under Xvfb (a
one-second transition gets one frame per refresh: Present delivered 58 vertical blanks for 60 frames on Xvfb's 60 Hz
counter; with `WINFORMS_NT_X11_PRESENT=0` and on SDL3 the paced clock at 60 Hz), `AnimationFrameClockTests` (the paced grid, refresh rates, display links with their idle stop, fallback, restart and
give-up, the macOS host time and refresh period,
the Linux portal motion settings and the SDL3 helpers), `AnimationListTests` (the list form of the shorthand, lists played together on their own timelines, composition),
`AnimationGhostTests` (Close and Hide synchronous with a ghost: its window options, its first frame equal to the last
frame of the form, the presented zoom-out, disposal at the end; menus; no ghost with reduce motion, theme animations
off, the classic theme or an `Animator` hide animation; the close animations of every theme),
`AnimationNativeViewTests` (a web view hidden while an ancestor is translated or faded, its picture in the layer at the
translated place, live again at the end; live under a top-level opacity or translation, hidden under a top-level
scale), `AnimationPopupDirectionTests` (the direction of a popup from its anchor, the mirrored keyframes, a context menu
above its point sliding up, a submenu opened leftwards), `AnimationRtlTests` (frames in a mirrored form equal the control moved in the mirrored layout, rotation/origin/clip
mirrored against the mirror image of the left-to-right frame, hit testing through the mirrored transform, the
flow-relative presets in left-to-right, right-to-left and mirrored containers).

## Limits

- No 3D transforms, skews or `matrix()`; `clip-path` is `inset()` in percentages only; lengths are logical
  pixels or percentages (no `em`, `vw`).
- Top-level scale and rotation need per-pixel alpha (opacity and translation only otherwise) and present the whole
  surface each frame. The ghost of a closing window shows its last frame: what the window would have painted later
  (a caret blink, a running animation inside) is frozen.
- macOS uses the CoreVideo display link (deprecated since macOS 15 for `NSView.displayLink`, still working; one link for
  the active displays, so a window on a second display of another rate is paced by the first one's refreshes). X11
  frames follow the monitor of the first mapped window of the application (one clock per application); with a
  compositor, Present reports the vertical blank, not when the compositor shows the frame (no `_NET_WM_FRAME_DRAWN`
  sync); SDL3 is paced by a timer on the primary display's rate (no vertical blank callback in SDL).
- A native web view shows a still picture while an ancestor animates (the page does not move meanwhile); engines
  whose capture is asynchronous show the previous picture, or the background, for the first frames.
- Verified headless (tests and screenshots) and, for the frame clocks of X11 (Present) and SDL3, under Xvfb; the Win32,
  macOS (CVDisplayLink, reduce motion), SDL3 on Windows and macOS (reduce motion), Android and iOS pieces are
  compile-checked (iOS not compiled here: no iOS workload), and their pure parts are unit tested. The ghost window and
  the native web view pictures are verified with the headless platform and web view only.
