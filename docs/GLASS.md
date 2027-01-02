# Glass

Toolbars, buttons and panels that float over the content of a form can be glass: they show what is behind them blurred
and bent at their rounded edge, with light on the rim and a shadow. It is the glass of iOS 26, and the same as in
MAUI-NT and WPF-NT.

![Glass in the ios-light theme, over something light and something dark](images/glass/glass-ios-light.png)

```csharp
Application.SetTheme("ios");

ToolStrip bar = new() { Dock = DockStyle.None, GripStyle = ToolStripGripStyle.Hidden, AutoSize = false, Size = new(190, 46) };
Glass.SetMaterial(bar, GlassMaterial.Bar);       // a toolbar
Glass.SetMaterial(shareButton, GlassMaterial.Bar); // a button that floats on its own
Glass.SetMaterial(infoPanel, GlassMaterial.Sheet); // a panel with text

form.Controls.AddRange([bar, shareButton, infoPanel, content]); // the first ones are on top
```

In the designer, add a `GlassProvider` to the form: the controls get the properties `GlassMaterial` and
`GlassAppearance`.

| Material | For | Light or dark |
|---|---|---|
| `Bar` | toolbars, buttons | follows what is behind it: dark over something dark, light over something light |
| `Sheet` | panels with text (thicker) | as the theme |

`Glass.SetAppearance(control, GlassAppearance.Light)` (or `Dark`) fixes it.

## What is on the glass

- Text is black or white. The glass control and the controls in it get that color as their `ForeColor` and raise
  `ForeColorChanged` when it changes. A `ForeColor` set on a control stays.
- Labels, check boxes, charts and other controls without a `BackColor` of their own are transparent.
- A button on a glass panel keeps its own face, and the text color the theme has for it (white on a filled default button).
- Buttons and the items of a tool strip show a rounded highlight under the mouse, when pressed and when checked.
- Images are drawn as they are. To choose others for dark glass, ask `Glass.IsDark(control)` in `ForeColorChanged`.

The corners are round (`GlassCornerRadius`), up to half of the height: a control of 46 pixels is a capsule.

## When it is solid

The same control is a solid rounded surface in its `BackColor` (`SystemColors.Window` when it has none), with a border:

- in a theme without glass. The metric `Glass` turns it on: 1 in `ios-light` and `ios-dark`, 0 in the others;
- with high contrast;
- where the system asks for less transparency: "Transparency effects" off on Windows, Reduce transparency on macOS and
  iOS, `prefers-reduced-transparency` in a browser;
- with `Glass.PreferSolid`, which is on by default over a remote connection (docs/REMOTE.md): everything that moves
  behind glass would have to be sent again with the glass.

`Glass.IsActive(control)` tells which it is. A theme of your own sets the metrics:

```json
{ "base": "windows11-light", "metrics": { "Glass": 1, "GlassCornerRadius": 12 } }
```

## Limits

- A form or a menu cannot be glass: a window does not see the desktop behind it.
- The glass shows what is below the control in the same window. Native views (web views, `WebView2`) are not in that
  picture.
- The shadow ends at the edge of the parent: leave some room around the control.

## How it works

`NTPainter` paints a window bottom to top on one back buffer, so the picture behind a control is there when its turn
comes: `NTGlassPane` draws the glass on it (`ImageEffects.DrawGlass` of System.Drawing-NT) before the control paints
itself. The one condition is that all of what the pane reads is painted in the same pass. `NTGlassPane.Extend` sees to it:
an invalid rectangle that touches a pane, with what its blur and its shadow reach, grows to cover it.

Content that scrolls under glass still moves its pixels; only the pane, and where its pixels went, are painted again.
The scroll layer (docs/ARCHITECTURE.md) is not used then. An animated control (docs/ANIMATIONS.md) has its glass drawn on
the back buffer, where the control is now, and not in its layer; rotated glass, and glass inside another control that is
animated, is a plain tinted surface for that time.
