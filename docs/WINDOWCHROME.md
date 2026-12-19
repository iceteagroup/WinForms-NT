# WindowChrome: custom title bars

`WindowChrome` extends the client area of a form over its caption and borders, as WPF's
`System.Windows.Shell.WindowChrome` does: the application draws its own title bar (an icon, tabs, a search box, a
toolbar...) while the window keeps moving, resizing, snapping and maximizing like a normal window, and the theme keeps
drawing the border, the rounded corners and the caption buttons over the content.

![The Gallery's "Custom title bar" demo (windows11-light, headless, 100 %)](images/windowchrome/demo-100.png)

```csharp
public class MainForm : Form
{
    public MainForm()
    {
        // The content covers the caption; the top 40 pixels drag the window.
        WindowChrome = new WindowChrome { CaptionHeight = 40, CaptionButtonForeColor = Color.White };

        Panel titleBar = new() { Dock = DockStyle.Top, Height = 40, BackColor = Color.FromArgb(32, 32, 32) };
        TextBox search = new() { PlaceholderText = "Search", Location = new Point(300, 9) };
        WindowChrome.SetIsHitTestVisibleInChrome(search, true);   // gets the mouse in the caption band
        titleBar.Controls.Add(search);
        Controls.Add(titleBar);
    }
}
```

The Gallery has the demo (File > Custom title bar, or `Gallery --chrome [buttons|splash]`): a dark title bar with the
application icon (a click opens the system menu), tabs and a search box in the caption and the theme caption buttons
drawn in white; a variant with the application's own caption buttons (`SetHitTest` + `SystemCommands`, a resize grip);
a borderless splash window with rounded corners and a draggable logo.

## API

Everything is in the `System.Windows.Forms` namespace: one `using` for WinForms code, and no clash with WPF's
`System.Windows.Shell` types in projects that reference both.

```csharp
public sealed class WindowChrome
{
    public int CaptionHeight { get; set; }                     // -1 (default): the theme caption + top border
    public Padding ResizeBorderThickness { get; set; }         // from the window edges; a negative side: the theme's
    public CornerRadius CornerRadius { get; set; }             // per corner; a negative corner: the theme's
    public Padding GlassFrameThickness { get; set; }           // frame material under the content (see below)
    public bool UseAeroCaptionButtons { get; set; } = true;    // the theme caption buttons over the content
    public NonClientFrameEdges NonClientFrameEdges { get; set; } // edges that keep the theme border
    public Color CaptionButtonForeColor { get; set; }          // extra: glyph color of the theme buttons (Empty: theme)
    public Rectangle CaptionButtonsBounds { get; }             // extra: where the theme buttons are (client coordinates)
    public static readonly Padding GlassFrameCompleteThickness; // new Padding(-1)

    public static void SetWindowChrome(Form form, WindowChrome? chrome);
    public static WindowChrome? GetWindowChrome(Form form);
    public static void SetIsHitTestVisibleInChrome(Control control, bool value);   // inherited by the children
    public static bool GetIsHitTestVisibleInChrome(Control control);
    public static void SetResizeGripDirection(Control control, ResizeGripDirection value);
    public static ResizeGripDirection GetResizeGripDirection(Control control);
    public static void SetHitTest(Control control, WindowChromeHitTest value);     // extra
    public static WindowChromeHitTest GetHitTest(Control control);
}

public struct CornerRadius { TopLeft, TopRight, BottomRight, BottomLeft }  // CornerRadius(int), CornerRadius(int, int, int, int)
[Flags] public enum NonClientFrameEdges { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8 }
public enum ResizeGripDirection { None, TopLeft, Top, TopRight, Right, BottomRight, Bottom, BottomLeft, Left }
public enum WindowChromeHitTest { Default, Client, Caption, Minimize, Maximize, Close }   // extra

public static class SystemCommands
{
    public static void MinimizeWindow(Form form);
    public static void MaximizeWindow(Form form);
    public static void RestoreWindow(Form form);
    public static void CloseWindow(Form form);                          // CloseReason.UserClosing
    public static void ShowSystemMenu(Form form, Point screenLocation); // the themed system menu
}

public partial class Form
{
    public WindowChrome? WindowChrome { get; set; }   // null (default): the normal themed frame
}
```

**Designer.** `Form.WindowChrome` is in the Window Style category; its converter (`WindowChromeConverter`) shows
"(none)" or "(WindowChrome)" with a drop-down and expands to the properties. The CodeDom serializer writes
`this.WindowChrome = new WindowChrome();` followed by the properties that differ from their defaults (an incomplete
`InstanceDescriptor`; `ShouldSerialize*`/`Reset*` for `ResizeBorderThickness`, `CornerRadius`, `GlassFrameThickness`
and `CaptionButtonForeColor`, `[DefaultValue]` for the others; `Form.ShouldSerializeWindowChrome`/`ResetWindowChrome`).
`CornerRadius` has a `CornerRadiusConverter` ("8, 8, 0, 0" or "8", `InstanceDescriptor`). The attached properties
(`SetIsHitTestVisibleInChrome`...) are set in code.

## Layout

With a chrome, the client area covers the **visible window**: `Size` does not change when the chrome is set or
removed, `ClientSize`, `ClientRectangle` and `DisplayRectangle` grow over the caption and the borders, and docking and
anchoring lay the controls out from the top-left corner of the window. What stays non-client:

- the invisible resize margin of the theme (`Window.ResizeMargin`, outside the visible frame: transparent pixels of
  the surface, as without chrome; on Windows the native window leaves it out and resize border windows cover it, see
  docs/ARCHITECTURE.md, "Win32 backend"; the classic theme paints its margin, so there the client area is the whole
  bounds);
- the theme border of the edges in `NonClientFrameEdges` (1 pixel, the 3D frame in the classic theme). The caption is
  never kept: replacing it is the point of the chrome.

Order matters: unlike `FormBorderStyle` (which keeps `ClientSize`), setting the chrome keeps `Size`, as the window of
WPF keeps its size, so a `ClientSize` set before it grows by the caption and borders, and a `ClientSize` set after it
is the extended client area (the whole visible window).

A **maximized** form keeps its content inside the working area: the margin of the maximized window is outside the
monitor and stays non-client (WPF content is clipped by 8 pixels there unless the application pads it). A theme switch
keeps `ClientSize`, as for every form, and the chrome semantics.

## Painting

The content paints the whole window. The chrome then draws, **over** the content (for a top-level form in the window
overlay, after the controls; for an MDI child after its children):

- the border of the visible window (theme colors `Window.Border.Active/Inactive`; the raised 3D edge in the classic
  theme);
- the rounded corners: `CornerRadius`, per corner, a negative corner meaning the theme's `Window.CornerRadius` (8 in
  the windows11 themes); the pixels outside become transparent and the border follows the arcs. Maximized windows and
  MDI children are square. A borderless form (`FormBorderStyle.None`) has no theme radius, but explicit radii round it
  (set the chrome before the form is shown: the platform window must be created with an alpha channel);
- with `UseAeroCaptionButtons`, the caption buttons of the theme at the place they have in the normal title bar
  (top-right; the macOS traffic lights at the top-left; GNOME and Material round buttons; classic 3D buttons), with
  their hover and pressed states, the accent and system caption colors of the windows11 themes on Windows, the
  minimize/maximize boxes and `HelpButton` as usual. `CaptionButtonForeColor` (extra) recolors their glyphs and derives
  the hover/pressed faces from it (10 %/20 %), for a title bar darker or lighter than the theme's. Their size is the
  theme's, whatever `CaptionHeight` is.

On whole device pixels at every scale (`NTFormChrome.GetFrameDevice`): an edge the content covers is snapped like the
clip of the client area (the pixels whose centers are inside, `NTPixelGrid.ToDeviceByCenters`), so the content fills
exactly the frame interior and the border is drawn over its outermost pixels; nothing outside the frame is kept (the
overlay clears the margin again, also for the right-to-left flip of an odd device width). The corners are computed per
device pixel (coverage of the outline and of the inner edge of the border): transparent outside, the border color on
the arc, the border blended over the content only along its inner edge, so no content color shows around the arcs.
Before, at 150 % an edge at 10.5 device pixels was rounded to 11 while the client clip covered pixel 10: a column of the
title bar color in the invisible margin, outside the border (`WindowChromeTests.Frame_ClipsTheContent_AndDrawsACrispBorderOverIt`:
100 to 200 %, normal at even and odd sizes and maximized, left to right and right to left).

`GlassFrameThickness` (no glass): the bands, from the visible window edges, where the theme paints its frame material
(the caption color, `Window.Caption.Back`/`BackInactive`, following the activation) under the content, after the
form's background; controls with a transparent background show the title bar color there, as WPF content shows the
DWM glass. A negative side (`GlassFrameCompleteThickness`) covers the whole window. It does not change the client
area.

## Hit testing and input

`NTFormChrome.HitTestChrome` answers, in this order (window coordinates of the form; RTL layouts mirror everything):

1. the theme **caption buttons** (when shown): Windows gets `HTCLOSE`, `HTMAXBUTTON` (the Windows 11 snap layouts),
   `HTMINBUTTON`; the buttons stay managed (hover, press, click);
2. controls with a **`ResizeGripDirection`** (the nearest one up the parents): that edge or corner, when the form is
   sizable and not maximized (else client);
3. controls with **`SetHitTest`** (the nearest value up the parents, also `IsHitTestVisibleInChrome`): `Caption`
   (drag, double click, system menu: a logo, an empty part of a toolbar), `Minimize`/`Maximize`/`Close` (the control
   gets the mouse; the platform knows what it is: `HTMINBUTTON`/`HTMAXBUTTON`/`HTCLOSE` on Windows);
4. the **resize border**: `ResizeBorderThickness` from the window edges (`Bounds`); the default (-1) is the theme's:
   the invisible margin and one pixel of the border at the sides and the bottom, 4 pixels at the top (where the frame
   has no margin); the corners reach 8 pixels into the window along the edges. Sizable forms in the normal state only;
5. the **caption band**: `CaptionHeight` pixels from the top of the client area (-1: the theme caption and top border,
   31 pixels in the built-in themes), unless the control under the point is hit-test visible in the chrome (inherited, as WPF) or is a
   nested form (an MDI child);
6. the client area.

Outside the visible window (the invisible margin, not resizing) the input goes through (`Transparent`).

**Input routing.** The same hit test routes the mouse inside WinForms-NT (`NTTopLevelWindow.HitTest`,
`Form.NTRouteThroughChrome`): on the caption band, the caption buttons, the resize border and `Caption` controls the
form gets the input as non-client input, so the controls there do not get it (like WPF, where only hit-test-visible
elements receive input in the caption). On the caption: a double click maximizes or restores a sizable form with a
maximize box, a right click opens the system menu (Restore, Move, Size, Minimize, Maximize, Close: the themed
`NTSystemMenu` where the platform does not show its own), a press moves the window (the platform drag below; MDI
children are moved in process). `SystemCommands` runs the same commands for buttons drawn by the application.

**Accessibility.** The theme caption buttons are push buttons of the form in the accessibility tree (after its
controls): named Minimize, Maximize/Restore, Close (the system menu strings, localized), with their screen bounds and
the Press default action. Custom chrome buttons are ordinary controls: give them an `AccessibleName` (the Gallery's
"Custom caption buttons" demo does).

## Per platform

| Platform | Caption | Resize border and grips | Buttons |
|---|---|---|---|
| Windows (Win32) | `HTCAPTION`: native drag, Aero Snap, double click, the native system menu | `HTLEFT`...: native resizing and snapping (in the invisible margin: the resize border windows around the HWND) | `HTMAXBUTTON` (snap layouts), `HTMINBUTTON`, `HTCLOSE`; their non-client messages are delivered to WinForms-NT as client ones (`Win32Mapping.IsManagedCaptionButton`) |
| macOS (AppKit) | `performWindowDragWithEvent:`, double click zooms | the backend's resize loop | managed |
| X11 | `_NET_WM_MOVERESIZE` (move) after the drag threshold; the press reaches the form first (double click, right click) | `_NET_WM_MOVERESIZE` (or the backend's own loop without a window manager) | managed |
| SDL3 | the hit test callback (`SDL_HITTEST_DRAGGABLE`) | `SDL_HITTEST_RESIZE_*` | managed |
| MDI children | in process (`Form.NT.ChildChrome.cs`) | in process, with the resize cursors | managed |
| Android, iOS | ignored: forms have no window frame there; `Form.WindowChrome` keeps its value without effect | | |

Verified: the headless platform (every rule, routing, painting, RTL, maximized, scale 1.5, MDI, themes;
`WindowChromeTests`), the Win32 `WM_NCHITTEST` mapping (`MappingTests`); the backends compile, and their mapping of
`PlatformHitTest` is the one the normal chrome already uses (the new `MinimizeButton` and `CloseButton` codes are
treated as client on macOS, X11 and SDL3).

## WPF mapping

| WPF (`System.Windows.Shell`) | WinForms-NT (`System.Windows.Forms`) | Differences |
|---|---|---|
| `WindowChrome.SetWindowChrome(window, chrome)` | `Form.WindowChrome`, `WindowChrome.SetWindowChrome(form, chrome)` | A property of the form (designer). |
| `CaptionHeight` (double, `SystemParameters.WindowCaptionHeight`) | `CaptionHeight` (int, -1 = theme) | Measured from the top of the client area (the visible window), not from the window bounds. |
| `ResizeBorderThickness` (Thickness) | `ResizeBorderThickness` (Padding, negative side = theme) | From `Bounds`, which include the invisible resize margin of the theme. The resize border wins over hit-test-visible controls (WPF lets them take it). |
| `CornerRadius` (`System.Windows.CornerRadius`, double) | `CornerRadius` (`System.Windows.Forms.CornerRadius`, int, negative = theme) | Drawn by WinForms-NT (antialiased border along the arcs); WPF's only affects the window region on Windows 7. |
| `GlassFrameThickness`, `GlassFrameCompleteThickness` | the same names | No glass (no DWM, every platform): the caption color painted under the content. The theme caption buttons do not need it (in WPF they only show where the glass is). |
| `UseAeroCaptionButtons` | `UseAeroCaptionButtons` | The theme's buttons (Windows 11, macOS traffic lights, GNOME, Material, classic), drawn by WinForms-NT on every platform. |
| `NonClientFrameEdges` | `NonClientFrameEdges` | A kept edge keeps the theme border; the top edge never keeps the caption. |
| `WindowChrome.IsHitTestVisibleInChrome` (attached, inherited) | `SetIsHitTestVisibleInChrome`/`GetIsHitTestVisibleInChrome` | Inherited by the child controls the same way. |
| `WindowChrome.ResizeGripDirection` (attached) | `SetResizeGripDirection`/`GetResizeGripDirection` | Flow-relative in an RTL layout (mirrored with it). |
| `SystemCommands.*Window`, `ShowSystemMenu` | `SystemCommands.*` (methods taking a `Form`) | No routed commands (`CloseWindowCommand`...): call the methods from `Click`. The menu is the themed one. |
| | `WindowChrome.SetHitTest`, `WindowChromeHitTest` | Extra: a control as caption or as a minimize/maximize/close button (snap layouts on Windows 11). |
| | `CaptionButtonsBounds`, `CaptionButtonForeColor` | Extra: lay out the title bar around the theme buttons; recolor them. |

## Screenshots

`WindowChromeTests` writes them (artifacts `screenshots/windowchrome-*.png` of the test run); the ones here:

![Demo at 150 %](images/windowchrome/demo-150.png)

![Custom caption buttons (SetHitTest + SystemCommands)](images/windowchrome/buttons-100.png)

![Borderless splash with a draggable logo](images/windowchrome/splash-100.png)

![The demo in the macos-light, classic and gnome-dark themes: the title bar content stays clear of the buttons (CaptionButtonsBounds)](images/windowchrome/themes.png)
