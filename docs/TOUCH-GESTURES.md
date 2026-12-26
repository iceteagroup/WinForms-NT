# Touch gestures: a design

Status: phases 1 to 5 are implemented in the core, on the backends that use its recognizer: Wayland, WebAssembly and
the remote backend (phones' browsers included). Android and iOS still have their own recognizers (see "Backends"): they
turn fingers into mouse and wheel input as before but raise none of the gesture events yet. Not done: the automation
actions ("Designer and automation") and touchpad gestures on the desktops ("Decisions"). "Implemented" below says what
differs from this design; "Today" describes what was there before.

WinForms-NT runs on phones and tablets (the Android and iOS backends, the browser backend, the remote backend in a
phone's browser, Wayland on touch screens). Today every backend turns fingers into the desktop input Windows Forms
knows: a tap is a click, a drag scrolls through the wheel, a long press is a right click, a pinch is Ctrl+wheel. That
stays: existing applications keep working unchanged on a phone. This design adds, on top of it, what the mouse cannot
say: a swipe, a continuous pinch, a long press while it is held, a pull to refresh, the fingers themselves. It also
moves gesture recognition, written five times today, into the core.

## Implemented

The API is the one under "API", in `Input/Gestures.cs`, `Control.Gestures.cs` and `Form.Gestures.cs`; the recognizer
is `NTTouchInput` (the design's `NTGestureRecognizer`), one per backend rather than per window. What differs from the
design, or was left open by it:

- **Long press** is a timer (`SystemInformation.LongPressTime`, 450 ms) started when the finger goes down, but only
  where a control in the chain has a `LongPress` handler; without one, long presses work as before (decided at the move
  or the lift). A long press taken while the finger is already the mouse (a button) withdraws the press
  (`CancelMouse`): no click.
- **Held presses.** A finger on a control whose chain has a `Pan` or `LongPress` handler is held back until it is known
  to be a tap, as on something that scrolls; a pan nobody takes there becomes a mouse drag from where the finger went
  down. `Swipe` and `Pinch` handlers hold nothing back: they are decided at the lift and with the second finger.
- **`PanEventArgs.Translation`** is measured from where the finger went down, so the Began phase already carries the
  movement past the slop (content that follows the finger stays under it).
- **Swipes** are raised from the control under the point where the finger went down. A movement counts when nothing
  on its axis could scroll that way at its start (a sideways flick on a vertical list), when the finger was the mouse
  from the start (a flick over a button; not the drag of a scroll bar thumb, a slider or a splitter), or when a pan was
  handed to the mouse; the control that took a `Pan` gets the swipe of its lift.
- **Pinch and rotate** begin together when the distance between the fingers changes by 8 pixels or their line turns by
  10 degrees; the controls that take either get the later phases. Nobody: Ctrl+wheel notches as in phase 2.
- **Raw touches** go to the nearest control under the first finger with a `TouchDown`, `TouchMove` or `TouchUp`
  handler, for every finger of the touch. Setting `Handled` on the first finger's `TouchDown` takes the whole touch (no
  mouse, no gestures) until every finger is lifted; `TouchEventArgs.IsCanceled` marks a `TouchUp` the platform cancelled.
- **Edge swipes** need a handler: while a form has one, a finger that goes down within 20 logical pixels of the left or
  right edge of the screen neither presses nor scrolls what is there; a quick horizontal lift raises `EdgeSwipe`.
- **Pull to refresh** is on `ScrollableControl`, `ListBox`, `ListView` and `DataGridView` (`PullToRefresh`,
  `RefreshRequested`), not yet on the modern lists. A short list that cannot scroll can still be pulled. Released past
  64 logical pixels, the content is held 56 pixels down with a turning spinner (drawn in the overscroll's gap) until the
  refresh completes: when the task set in `RefreshRequestedEventArgs.Deferral` finishes, at `Complete()`, or, without a
  task, when the handlers return.
- **Built-in controls:** OrgChart zooms continuously with a pinch around the fingers' center; GanttView (three time
  scales) and MapView (whole tile levels) step a level each time the fingers are 1.6 or 2 times further apart; an
  application's own `Pinch` handler on them wins. A swipe over a `TabControl`'s pages goes to the next or previous page.
  `ListView.ItemSwiped` and `DataGridView.RowSwiped` report the item or row under a swipe nobody else took.
- **Remote page:** the areas of controls with `Pan` or touch handlers or pull to refresh, and the edge zones of a form
  with an `EdgeSwipe` handler, are sent as parts where the page does not scroll ahead of the server (the "opaque" parts
  of its scroll regions, as for controls that take the wheel); the server's recognizer decides there.
- **Designer:** the events and `PullToRefresh` are in the property grid's "Touch" category.
- `GestureTests` covers the recognizer's rules, the built-in controls and pull to refresh.

## Goals and non-goals

Goals:

- Gestures a control can handle itself, as events on `Control`, raised like `MouseDown`: always, with nothing to turn
  on. A control with no handler, or a handler that does not set `Handled`, behaves exactly as today.
- The same gestures, the same rules and the same events on every target: an application in a phone's browser through
  the remote backend, the same application compiled to WebAssembly (the browser backend), native on Android and iOS,
  and on the touch screens of the desktop backends.
- One recognizer in the core, not one per backend.
- Names and shapes developers know from WPF, .NET MAUI, UIKit and Android.

Non-goals:

- Replacing the translation to mouse and wheel events. A gesture no control handles is translated as today.
- WPF's manipulation model (inertia processors, manipulation containers, pivots). The pieces exist in the core (`NTFling`,
  `NTOverscroll`) and stay internal.
- Pen input beyond telling it apart from a finger.

## Today

Each touch backend has its own recognizer with the same rules (`AndroidPlatform.Touch.cs`, `IOSPlatform.Touch.cs`,
`BrowserPlatform.Touch.cs`, `RemotePlatform.Touch.cs`, `WaylandTouch.cs`; the remote page repeats the rules in JavaScript
to predict them, `winforms-nt-remote.js` and `remote-scroll.js`). The core helps with `NTTopLevelWindow.Touch.cs` (docs/ARCHITECTURE.md, "Touch
and on-screen keyboards").

| Finger | Becomes | Where |
|---|---|---|
| Tap | Click; on something that scrolls the press is held back until the lift | all |
| Second tap soon after | Double click | all |
| Drag on something that scrolls (`GetTouchPanTarget`) | Wheel deltas through `TouchPan` and `ScrollChain`, fling on the lift (`NTFling`), overscroll at the end (`NTOverscroll`) | all |
| Drag elsewhere (a thumb, a slider, a splitter, a map: `NTIsTouchDragged`) | Left button down, mouse moves | all |
| Still for 450 ms, then lifted, on a control with a context menu (`HasContextMenuAt`) | Right click | all |
| Still for 450 ms, then moved | Mouse drag (Kanban cards) | all |
| Two fingers pinching | Ctrl+wheel notches (OrgChart, Gantt, MapView zoom with them) | Android, iOS (since phase 2: all) |
| A tap outside the text editor | The focus leaves it, the keyboard closes (`TouchFocus.cs`) | all |

What a control sees is the result: `Click`, `MouseDown`, `MouseWheel`, `DoubleClick`. It cannot tell a finger from the
mouse, it cannot see a swipe, a long press while it is held, or a zoom between two wheel notches.

The five copies already drift: pinch exists on Android and iOS only (the remote page ignores every finger but the
first), the tap delay and the long-press rules differ in details, and each fix is made five times.

## Overview

Three layers, each useful alone, in this order:

1. **The source of mouse events.** `MouseEventArgs.Source` (`Mouse`, `Touch`, `Pen`): existing handlers can adapt (no hover
   effects, larger targets) without any new event.
2. **One recognizer in the core.** The backends send raw touches (`IPlatformWindowSink.OnTouch`); the core recognizes
   gestures and does what the backends do today. No public API changes; the backends lose their copies, and every
   target gets every gesture (pinch on the remote page, on WebAssembly).
3. **Gesture events.** Raised on the control under the finger (`Swipe`, `LongPress`, `Pinch`, `Pan`...) before the
   translation. A handler that sets `Handled` takes the gesture: no mouse or wheel events for it. Otherwise it is
   translated as today.

Why not opt-in. A finger has to be given to someone from its first pixels of movement: a canvas that pans, or the list
around it that scrolls. On every target but one the recognizer runs in the application's process, raises `Pan`
(phase `Began`) synchronously when the movement starts, and the handler's `Handled` decides at once: no declaration is
needed. The one target where the decision is made before the application can answer is the remote backend, whose page
scrolls under the finger itself; there the server tells the page where controls have gesture handlers ("Targets"), so
having a handler is the declaration. Most gestures need no decision at all: a horizontal flick on a row of a list that
scrolls vertically scrolls nothing horizontally, and is a `Swipe`.

## API

### The source of mouse events

```csharp
public enum PointerSource { Mouse, Touch, Pen }

public class MouseEventArgs : EventArgs
{
    // New: what made the event. Mouse for events raised by code and on the desktop backends' mice.
    public PointerSource Source { get; }
}
```

`Click` and `DoubleClick` take `EventArgs`; their handlers read `Control.LastPointerSource` (static, the source of the
last pointer input) when they need it. Binary compatibility: added members only (docs/BINARY-COMPAT.md).

How it works (implemented, `NT/NTPointerInput.cs`): each backend reports the device of the input it delivers
(`NTPointerInput.Report`): a finger that went down, a mouse or touchpad that moved, a pen. The mouse events made from a
finger later (a tap's delayed release, a long press, a fling's wheel steps) keep the finger's source. While the core
dispatches platform input (the `IPlatformWindowSink` mouse methods, `TouchPan`, `ChainedMouseWheel`), every
`MouseEventArgs` made gets that source, including those the controls make from it (a grid's
`DataGridViewCellMouseEventArgs`); outside a dispatch, events raised by code are `Mouse`. The reports: the remote and
browser pages send 0 (mouse), 1 (finger) or 2 (pen) in the pointer slot of their mouse events (it was 0 or 1, a pen
went as a mouse); Android reads the pointer's tool type (`Stylus`, `Eraser`: pen; `Mouse`: mouse); iOS the touch's type
(`Stylus`: pen; `IndirectPointer`: mouse); Wayland its devices (`wl_pointer`: mouse, the tablet protocol: pen,
`wl_touch`: finger). The desktop backends without touch report nothing: their events are `Mouse`.
`PointerSourceTests` covers it.

### No declaration

There is no property to turn gestures on. What the recognizer needs to know ahead (on the remote backend only, see
"Targets") it derives from the handlers attached: a control with a `Pan`, `Swipe`, `Pinch` or `Rotate` handler, or that
overrides the matching `On...` method (`Control.NTHandlesGesture(kind)`, true for an override or a subscribed event, as
the core already finds wheel handlers for `NTMayTakeWheel`). Built-in controls may handle gestures of their own later (a
`PictureBox` with zoom, a `TabControl` swiping between pages, OrgChart, Gantt and MapView zooming smoothly); none does in
this design.

### Events

All the gesture arguments derive from one class:

```csharp
public enum GesturePhase { Began, Changed, Ended, Canceled }

public class GestureEventArgs : HandledEventArgs
{
    public GesturePhase Phase { get; }
    public Point Location { get; }        // client coordinates of the control (the fingers' center for two)
    public PointerSource Source { get; }
}
```

| Event (on `Control`) | Arguments | When |
|---|---|---|
| `LongPress` | `LongPressEventArgs` (a `GestureEventArgs`) | A finger held still for `SystemInformation.LongPressTime` (450 ms): `Began` while it is held, `Ended` when it lifts, `Canceled` when it moves away first. |
| `Swipe` | `SwipeEventArgs`: `Direction` (`Left`, `Right`, `Up`, `Down`), `Velocity` (logical pixels per ms), `Distance` | A quick flick that scrolled nothing on its axis, or the end of a pan the control owned: raised once at the lift (`Ended`). See "Recognition". |
| `Pan` | `PanEventArgs`: `Translation` (since `Began`), `Delta` (since the last event), `Velocity` | A finger dragged: `Began` past the slop, `Changed` per movement, `Ended` with the release velocity (the control flings itself, or not), `Canceled`. |
| `Pinch` | `PinchEventArgs`: `Scale` (since `Began`, 1 at the start), `ScaleDelta`, `Center` | Two fingers: `Began` when they move apart or together past the slop, `Changed` per movement, `Ended` when one lifts. |
| `Rotate` | `RotateEventArgs`: `Angle` (degrees since `Began`), `AngleDelta`, `Center` | Two fingers turning. Raised alongside `Pinch` (one gesture, two readings). |
| `TouchDown`, `TouchMove`, `TouchUp` | `TouchEventArgs`: `Id`, `Location`, `Pressure`, `IsPrimary` | Every finger, as it comes (signatures, drawing, games). No recognition. |

Each event has its `On...` method (`OnSwipe`, `OnLongPress`...) and is in the designer's "Touch" category.

Two higher-level additions, built on the same machinery:

| Member | What it is |
|---|---|
| `ScrollableControl.PullToRefresh` (bool) and `RefreshRequested` (event, `RefreshRequestedEventArgs` with `Complete()` and a `Task`-returning `Deferral`) | At the top, a pull past a threshold (the overscroll of `NTOverscroll`, further than 64 logical pixels) shows a spinner in the gap and raises `RefreshRequested`; the content stays pulled down until the handler completes, then springs back. Also on `ListBox`, `ListView`, `DataGridView` and the modern lists. |
| `Form.EdgeSwipe` (event, `SwipeEventArgs`) | A swipe that starts within 20 logical pixels of the left or right edge of the screen: opens a drawer, goes back. Raised only when the form has a handler (the system's own edge gestures, such as iOS's back swipe, win otherwise). The modern shells use it for their navigation drawer. |

Tap and double tap get no events of their own: `Click` and `DoubleClick` are them, and `MouseEventArgs.Source` /
`LastPointerSource` tell a finger. Two-finger tap and press-and-tap (Windows' `WM_GESTURE` has them) are left out: they
are rare on phones and have no common meaning.

## Recognition

One recognizer per top-level window (`NTGestureRecognizer`, in `NT/`), fed with raw touches. Its states and constants
are today's (the backends agree on them; the constants become `SystemInformation` values):

| Constant | Value | What it decides |
|---|---|---|
| Touch slop | 8 logical pixels | Below: still a tap or a long press. |
| Long press | 450 ms | A finger still that long is a long press. |
| Axis lock | 2:1 | The first movement decides the axis (one axis when one is twice the other). |
| Velocity | least squares over the last 80 ms; 0 when still for the last 40 ms | Fling and swipe speed (`NTVelocityTracker`). |
| Swipe | at least 0.3 px/ms at the lift, at least 30 px, at most 400 ms from the start, within 30° of the axis | A swipe, not a slow drag. |
| Pinch slop | 8 px change of the distance between the fingers | A pinch, not two fingers resting. |

**Who gets the finger.** When a finger moves past the slop:

1. `Pan` (`Began`) is raised on the control under the point where the finger went down, then on its parents up to the
   top-level window (bubbling, as `HandledEventArgs` events do in the core), until one sets `Handled`: that control
   owns the movement (a chart, a whiteboard, a carousel). It gets the `Changed` and `Ended` phases, and a `Swipe` too if
   the lift is quick enough.
2. If none does, the movement scrolls as today (`GetTouchPanTarget`, `TouchPan`, the fling, the overscroll), on the axis
   the movement locked to.
3. At the lift, if the movement was quick enough for a swipe (the table above) and nothing scrolled on its axis (the
   controls under the finger were at their end or do not scroll that way: the row of a vertical list flicked
   sideways), `Swipe` is raised, bubbling the same way. An unhandled swipe is dropped (there is no mouse equivalent).

A second finger raises `Pinch` and `Rotate` (`Began`), bubbling from the control under the fingers' center; when none
handles them, Ctrl+wheel notches as today. `LongPress` (`Began`) bubbles from the control under the finger; when none
handles it, the long press does what it does today (right click, mouse drag).

**Handled or translated.** Each gesture event comes before the translation. `Began` decides: if a handler sets
`Handled`, the whole gesture is the control's (no mouse down, no wheel, no click at the end); if not, the gesture is
translated as today and the later phases go to nobody. `Swipe` is raised at the lift only, so it never changes what the
movement did.

**Mouse capture and focus.** A handled gesture does not capture the mouse and does not move the focus; a tap still
does (a click).

**Events raised by code.** `MouseEventArgs.Source` is `Mouse` for the events raised by code (`OnMouseDown(new
MouseEventArgs(...))`); a new constructor overload takes a source.

## Backends

The backends send what the platform gives, nothing recognized:

```csharp
public interface IPlatformWindowSink
{
    // New, default no-op: a finger went down, moved, lifted or was canceled (surface coordinates, logical pixels).
    void OnTouch(PlatformTouch touch) { }
}

public readonly record struct PlatformTouch(int Id, PlatformTouchAction Action, PointF Location, float Pressure, long Timestamp, bool IsPrimary);
```

`NTTopLevelWindow` feeds `NTGestureRecognizer`, which does what the backends do today (holds the press of a tap back,
pans, long-presses, pinches into Ctrl+wheel) and raises the new events. The fling's frames come from the platform's frame
clock (`IPlatformFrameClock`: `Choreographer`, `CADisplayLink`, `requestAnimationFrame`) as today.

**Implemented (phase 2).** Simpler than the sketch above, with no new sink method and no switch: the recognizer is
`NTTouchInput` (`NT/NTTouchInput.cs`), one per backend, fed the fingers with their ids and times
(`Down`, `Move`, `Up`, `Cancel`). It turns them into the mouse, the wheel and the fling through the window it is given
(`INTTouchWindow`: the sink, and the backend's own pointer methods, so the backend's mouse window and capture stay
right). The backend keeps only what is its own:

- the fling's clock: `StepFling(now)` on its frame (`requestAnimationFrame` on WebAssembly, the Wayland frame callback),
  or `ExternalFling` where the frames are someone else's (the remote page steps the fling itself and sends the steps);
- hooks: `FingerDown` (the WebAssembly and remote pages arm their on-screen keyboard for a tap on a text editor),
  `PressHeld` (activating the window when a held-back press starts), `FlingStarted` (asking for frames).

Moved: Wayland (`WaylandTouch` is now a thin wrapper), WebAssembly (`BrowserPlatform.Touch.cs`) and the remote backend
(`RemotePlatform.Touch.cs`). The WebAssembly and remote pages now send every finger: the primary one as before, the
others as event 26 (`FINGER`: kind, window, x, y, pointer id, time), so a pinch works there. Android and iOS keep their
recognizers for now (they cannot be built in every development environment, and are moved when they can be tested on
devices); their pinch goes through the same `NTTouchInput.PinchNotch`.

**A pinch never scrolls.** Its Ctrl+wheel notches go to the nearest control under the fingers' midpoint that zooms with
them (`Control.NTTakesPinch`: OrgChart, GanttView and MapView say `NTZoomsWithWheel`; a control with a `MouseWheel`
handler, or an application's control overriding `OnMouseWheel`, may), and nowhere else: a panel or a list that would
only scroll with the wheel does not get them (`NTTouchInput.IsPinchNotch`). A mouse wheel with Ctrl down still scrolls
them, as on Windows.

## Targets

The same recognizer and the same events everywhere; what differs is how fingers reach the core and whether the
application answers in time:

| Target | Fingers come from | The application answers |
|---|---|---|
| Native Android | `MotionEvent` (`AndroidPlatform.Touch.cs`, all pointers) | In the same process, synchronously: `Handled` at `Began` decides at once. |
| Native iOS | `UITouch` (`IOSPlatform.Touch.cs`, all touches) | The same. |
| WebAssembly (browser backend) | DOM pointer events of every finger (`BrowserPlatform.Touch.cs`; today only the primary one) | The same: the page's events are handled by .NET in the page, before the next frame. |
| Remote backend, a phone's browser | DOM pointer events of every finger, sent to the server (`RemotePlatform.Touch.cs`; today only the primary one) | A round trip later. The page scrolls under the finger itself (docs/REMOTE.md, "Local scrolling"), so it must know beforehand where it must not: see below. |
| Desktop touch screens | Wayland `wl_touch` (`WaylandTouch.cs`); later X11 (XInput2 touch), SDL touch events, Windows pointer messages | In the same process. Precision touchpads are an open question. |

**The remote page.** With its scroll regions, each window frame already carries the parts where the wheel does not reach
the page (`Opaque`), as it carries the window's text areas for the on-screen keyboard (`setTextAreas`). It also gets the
areas of the controls with gesture handlers and which kinds (a rectangle and flags from `NTHandlesGesture`), when they
change. Over an area with a `Pan` handler the page predicts no pan: it sends the finger and the server decides (the
handler may not set `Handled`, and the content then scrolls, a round trip late, the price of a handler that sometimes
declines). Over an area with a `Swipe` handler only, the page predicts as usual: a swipe never changes the movement. The
page sends every finger with its id (today it drops all but the first), so the server's recognizer sees pinches and
rotations; it still predicts one-finger pans only. The constants (slop, long press, swipe thresholds) come with the page's
state, so the page's prediction and the server's recognizer never disagree.

## Designer and automation

- The events appear in the designer's property grid (docs/DESIGNER.md), category "Touch".
- Automation (docs/MCP.md) gets actions that perform gestures through the recognizer, so tests and agents use the real
  path: `swipe(control, direction)`, `long_press(control, point)`, `pinch(control, scale)`, `pan(control, dx, dy)`.

## Testing

- **Recognizer tests (headless):** synthetic touch sequences with times, for every row of the "Recognition" table and
  the arbitration rules (a horizontal flick on a row in a vertical list: `Swipe` on the row, no scroll; a slow vertical
  drag on the same row: the list scrolls; a `Pan` handler that sets `Handled` on a canvas in a scrolled panel: the
  canvas pans, the panel does not scroll).
- **Every target:** the same sequences through each backend's `OnTouch` (recorded `MotionEvent`, `UITouch`, DOM and
  `wl_touch` input), and the same events out.
- **Parity:** each backend's raw touches go through `OnTouch` and nothing else; a test per backend replays recorded
  platform events.
- **Remote:** `tests/remote` with CDP touch events (two fingers for pinch), and the page's prediction checked against
  the server's decision over the areas with gesture handlers.
- **Compatibility:** with no gesture handlers, the sequence of mouse and wheel events for recorded gestures is the same
  as today's (recorded before the migration).

## Phases

1. `MouseEventArgs.Source`, `Control.LastPointerSource`. Small, useful at once.
2. One recognizer in the core (`NTTouchInput`); the backends moved one by one; pinch on the remote page and on
   WebAssembly. No public API. Implemented, except Android and iOS (above).
3. `LongPress`, `Swipe`, `Pan`, `ScrollableControl.PullToRefresh`; the remote page's gesture areas. Implemented.
4. `Pinch`, `Rotate`; every finger from the WebAssembly and remote pages. Implemented.
5. `Form.EdgeSwipe`, `TouchDown`/`TouchMove`/`TouchUp`; built-in controls that handle gestures. Implemented.

Left: Android and iOS onto `NTTouchInput` (their gestures follow), the automation actions, touchpad gestures.

## Prior art

| Toolkit | What it has | Taken here |
|---|---|---|
| WPF | `TouchDown/Move/Up`, `Manipulation*` (translation, scale, rotation, inertia), `IsManipulationEnabled` | Raw touches, routed (bubbling) gesture events. Not the opt-in flag, the manipulation containers or the pivots. |
| .NET MAUI | `TapGestureRecognizer`, `SwipeGestureRecognizer`, `PanGestureRecognizer`, `PinchGestureRecognizer`, `RefreshView` | The gesture names, pull to refresh. Events on the control instead of recognizer objects (the Windows Forms way). |
| UIKit | `UIGestureRecognizer` subclasses with states (began, changed, ended, canceled), failure requirements | The phases; the arbitration by `Handled` at `Began` instead of failure dependencies. |
| Android | `GestureDetector` (onFling, onLongPress, onScroll), `ScaleGestureDetector`, `SwipeRefreshLayout` | The constants (slop, long press), pull to refresh. |
| Windows | `WM_GESTURE` (zoom, pan, rotate, two-finger tap, press and tap), never exposed by Windows Forms | Zoom, pan and rotate; not the two Windows-only taps. |

## Decisions

Answers to the questions this design left open:

- **Pinch in the zooming controls: yes.** OrgChart, GanttView and MapView handle `Pinch` themselves (a smooth zoom
  around the fingers' center) once `Pinch` exists (phase 4); the Ctrl+wheel notches stay for the controls that do not.
- **Row-level swipes: yes.** `ListView.ItemSwiped` and `DataGridView.RowSwiped` (the item or row under the finger, the
  direction) come with `Swipe` in phase 3.
- **Precision touchpads: yes.** The desktop backends raise the gesture events for touchpad gestures (two-finger swipe,
  pinch) where the platform reports them: Wayland `zwp_pointer_gestures_v1`, X11 XInput2 gesture events, Win32
  `WM_GESTURE`/`DirectManipulation`; a touchpad pinch then zooms as a finger pinch does.
