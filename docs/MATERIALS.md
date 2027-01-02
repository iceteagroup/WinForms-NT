# Materials

Any control on a form can be made of a material in place of its background: glass, metal, wood, leather and
others. WPF-NT and MAUI-NT
have the same materials with the same names.

![Frosted and clear glass in the ios-light theme, over something light and something dark](images/materials/glass-ios-light.png)

```csharp
toolStrip.Material = new GlassMaterial();
detailsPanel.Material = new FrostedGlassMaterial { Blur = 12 };
sidePanel.Material = new AcrylicMaterial { Tint = Color.FromArgb(120, Color.White) };
header.Material = new MetalMaterial { Color = Color.Gold, Finish = MetalFinish.Polished };
card.Material = new LeatherMaterial { Stitched = true };
footer.Material = null; // its own background
```

`Material` is a property that the class `Nt` adds to `Control` (C# 14). In older C# and in Visual Basic, call
`Nt.SetMaterial(control, material)`. In XAML (docs/XAML.md):

```xml
<ToolStrip x:Name="toolStrip1" Nt.Material="Glass" />
<Panel x:Name="details">
  <Nt.Material>
    <FrostedGlassMaterial Blur="12" />
  </Nt.Material>
</Panel>
```

The names are
`Glass`, `FrostedGlass`, `Acrylic`, `Metal`, `Wood`, `CarbonFiber`, `Leather`, `Paper`, `Stone`, `Plastic`, `Soft`,
`Holographic` and `None`. In the designer, add a `MaterialProvider` to the
form: the controls get the properties `Material` and `CornerRadius`.

![Metal, wood, carbon fiber, leather, paper, stone, plastic, soft and holographic surfaces](images/materials/opaque.webp)

| Material | Looks like | Light or dark |
|---|---|---|
| `GlassMaterial` | clear glass that bends what is behind its edge, for everything that floats over the content | follows what is behind it |
| `FrostedGlassMaterial` | a `GlassMaterial` with more blur and tint, for panels with a lot of text | as the theme |
| `AcrylicMaterial` | a strong blur and a tint, flat, without the edge and the light of glass | as the theme |
| `MetalMaterial` | a brushed or polished plate | as its color |
| `WoodMaterial` | a board with its grain; oak, or walnut, ash and others with a color | as its color |
| `CarbonFiberMaterial` | woven fiber under a clear coat | as its color |
| `LeatherMaterial` | a fine grain, with a seam along the edge on request | as its color |
| `PaperMaterial` | a slightly rough, matte sheet | as its color |
| `StoneMaterial` | marble with veins, slate or concrete | as its color |
| `PlasticMaterial` | glossy or matte plastic | as its color |
| `SoftMaterial` | a surface of the color of what it lies on, raised or pressed in | as its color |
| `HolographicMaterial` | a foil that shines in all colors | as its color |

Nothing shows through the materials from `MetalMaterial` on (`OpaqueMaterial`); glass and acrylic are a `BackdropMaterial`.

| Property | Of | Default | Meaning |
|---|---|---|---|
| `Tint` | glass, acrylic | its own | the color over what is behind; `Color.Transparent` for none |
| `TintOpacity` | glass, acrylic | that of the tint | 0 (clear) to 1 (solid), with the light or dark tint of the material too |
| `Appearance` | glass, acrylic | `Automatic` | `Light` and `Dark` fix it |
| `Blur` | glass, acrylic | 3, 8 (frosted), 20 (acrylic) | in pixels |
| `Refraction` | glass | 0.8 | how far the edge bends the picture: 0 not at all, 1 a lot |
| `Thickness` | glass | 15 | the width of the bent edge, in pixels |
| `Highlight` | all but acrylic | 0.85 | the light on the rim, 0 to 1 |
| `Saturation` | glass | 1.35 | of what is behind; 1 keeps it |
| `Color` | all but glass, acrylic | `Color.Empty`, its own | any color; that of what it lies on for `SoftMaterial` |
| `Finish` | metal | `Brushed` | `MetalFinish.Polished` mirrors a horizon |
| `Finish` | plastic | `Glossy` | `PlasticFinish.Matte` has no reflection |
| `Kind` | stone | `Marble` | `StoneKind.Slate` and `StoneKind.Concrete` |
| `Stitched` | leather | `false` | a seam along the edge |
| `Pressed` | soft | `false` | pressed in, not raised |

Controls can share a material. To change a property of it repaints all of them.

## What is on a material

- Text is black or white. The control and the controls in it get that color as their `ForeColor` and raise
  `ForeColorChanged` when it changes. A `ForeColor` set on a control stays.
- Labels, check boxes, charts and other controls without a `BackColor` of their own are transparent.
- A button on a panel keeps its own face, and the text color the theme has for it (white on a filled default button).
- Buttons and the items of a tool strip show a rounded highlight under the mouse, when pressed and when checked.
- Images are drawn as they are. To choose others for a dark material, ask `Nt.IsMaterialDark(control)` in
  `ForeColorChanged`.

The corners are round, up to half of the height: a control of 46 pixels is a capsule in the iOS themes. The metric
`MaterialCornerRadius` of a theme sets the radius (8, iOS 23), and `Nt.SetCornerRadius(control, 16)` or
`Nt.CornerRadius="16"` that of one control.

## When it is solid

Materials show in every theme. Glass and acrylic are a solid rounded surface in the `BackColor` of the control
(`SystemColors.Window` when it has none), with a border:

- with high contrast (the others too);
- where the system asks for less transparency: "Transparency effects" off on Windows, Reduce transparency on macOS and
  iOS, `prefers-reduced-transparency` in a browser;
- with `Nt.PreferSolid`, which is on by default over a remote connection (docs/REMOTE.md): everything that moves behind
  glass would have to be sent again with the glass.

`Nt.IsMaterialActive(control)` tells which it is.

## Limits

- A form or a menu cannot have a material: a window does not see the desktop behind it.
- Glass and acrylic show what is below the control in the same window. Native views (web views, `WebView2`) are not in
  that picture.
- The shadow ends at the edge of the parent: leave some room around the control.

## How it works

`NTPainter` paints a window bottom to top on one back buffer, so the picture behind a control is there when its turn
comes: `NTMaterialPane` draws the glass on it (`ImageEffects.DrawGlass` of System.Drawing-NT; the plates are drawn by `ImageEffects.DrawSurface`) before the control paints
itself. The one condition is that all of what the pane reads is painted in the same pass. `NTMaterialPane.Extend` sees to it:
an invalid rectangle that touches a pane, with what its blur and its shadow reach, grows to cover it.

Content that scrolls under glass still moves its pixels; only the pane, and where its pixels went, are painted again.
The scroll layer (docs/ARCHITECTURE.md) is not used then. An animated control (docs/ANIMATIONS.md) has its glass drawn on
the back buffer, where the control is now, and not in its layer; rotated glass, and glass inside another control that is
animated, is a plain tinted surface for that time.
