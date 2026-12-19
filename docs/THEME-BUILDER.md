# Theme builder

`samples/ThemeBuilder` is a standalone WinForms-NT application that creates and edits theme files
([THEMES.md](THEMES.md)) with a live preview:

```bash
dotnet run --project samples/ThemeBuilder              # a new theme based on windows11-light
dotnet run --project samples/ThemeBuilder -- ocean.json  # open a theme file
```

A theme made with the builder is a built-in **base theme** plus the values that replace or add to it, written as a
theme file with `"base"`, so that it only holds what differs:

```json
{
  "name": "violet",
  "base": "react-light",
  "palette": { "Accent": "#7C3AED", "Highlight": "@Accent" },
  "metrics": { "Window.CornerRadius": 12 }
}
```

An application loads it with `Application.SetTheme("violet.json")`. **File > Export standalone theme** writes a theme
without a base that has every value of the base chain instead.

![A new theme](images/theme-builder/new-theme.png)

## Editors

| Page | What it edits |
|---|---|
| Quick | The file name, display name, author and description (the base theme's are shown as hints: they are not this theme's); the base theme and the color mode (light or dark, or as the base); the accent color, with its shades (`AccentDark`, `AccentLight`, `AccentHover`), the selection colors and, where the base has them, the default button and the checked check box derived from it; the contrast checks; the colors most applications notice; the corner radii, caption and scroll bar sizes; the window chrome (Windows, classic, macOS, GNOME, Material); the title font; animations on or off. |
| Colors | The whole palette: a swatch, the name, the value (`#RRGGBB`, `#AARRGGBB`, `@Name`, a color name, `/NN%` opacity; `@` references are completed while typing) and the base value. Double-click a swatch or "Pick color..." for the color dialog. Below the list: the colors and parts that use the selected color, so a change of `Accent` is known to reach `Button.HotBorder`, `Check.HotGlyph`... |
| Metrics, Fonts, Animations, Info | The other named values, with a description of the names the theme engine reads (also those a base theme does not list, whose default is in code). |
| Parts | The visual style parts (`CLASS/part/state` keys): the base style and this theme's style as JSON. |
| Images | The images of the theme (`"images"`: a name and a base64 PNG), used by parts as `{ "image": "name", "imageMargins": [l, t, r, b] }` (9-slice). Import (any PNG, BMP or JPEG is stored as PNG), replace, rename, export, remove; the selected image enlarged by a whole factor without smoothing, and the parts that use it. |
| JSON | The theme file; it can be edited and applied. |

Overridden values are bold. An empty value, the base value or "Reset to base" (Delete) removes an override. The lists
filter by name or value, by group (the prefix of the names: `Button`, `Edit`, `Window`...) and to the overridden values.
Edit has undo and redo (Ctrl+Z, Ctrl+Y) of every change; a theme file can also be dropped on the window, and
File > Open recent lists the last eight files (kept in the user's application data folder,
`WinForms-NT/ThemeBuilder/settings.json`).

![A violet accent on react-light, the palette](images/theme-builder/violet-react.png)

### Contrast

The quick page rates the text colors on their backgrounds with the WCAG 2 contrast ratio: text, field text, disabled
text, selected text, buttons, the default button, menus, tooltips, the title bar and links. AA needs 4.5 : 1 (3 : 1
for large text), AAA 7 : 1; disabled text is held to 3 : 1. Translucent colors are measured over the surface they are
drawn on. Pairs whose colors the base theme does not have are left out.

![A theme whose selected and disabled text are too light](images/theme-builder/sand-contrast.png)

## Preview

The theme is applied to the preview only (`Application.SetTheme(Control, Stream)`, [THEMES.md](THEMES.md#a-part-of-the-user-interface-with-its-own-theme)):
the preview pages, their menus, drop-down lists and tooltips, and the windows, message boxes and common dialogs opened
from the preview. The builder itself keeps the application theme, whatever is being edited, so a theme with unreadable
colors never makes the editor unreadable. With **Live preview** (F6, on by default) every change is applied a quarter
of a second after it is made; without it the preview keeps the theme last applied and F5 applies the changes. A theme
the engine rejects is reported in the status bar and the previous one stays. **Compare** (F7) shows the base theme in
the preview while it is on, to see what the theme changes; F7 again goes back.

The preview pages: controls (buttons, check boxes, radio buttons and toggle switches, text boxes, combo boxes, date
and number pickers, range controls, the calendar, scroll bars), lists and data (tree, list boxes, a grouped list view,
a data grid with check box, combo box and button columns, a property grid), menus and containers (menu, tool and
status strips, a context menu, split container, tabs, group box and panels), windows and dialogs (embedded forms that
show the window chrome, real windows, message boxes and the common dialogs) and the modern controls.

![A dark theme, the parts and a menu](images/theme-builder/ocean-dark.png)

![A GNOME based theme, its file and the window chrome](images/theme-builder/forest-gnome.png)

![A button face from an image (9-slice)](images/theme-builder/glossy-images.png)

## Self-test

`--selftest` checks the builder end to end, headless: every built-in theme read as a document is accepted by the
theme engine (as overrides of its base and standalone); references, their users and the contrast ratio; the real
window driven with the mouse and the keyboard (a color typed in the palette grid, a metric that is not a number
refused, an accent preset, Ctrl+Z and Ctrl+Y, F5, F6 and F7, a name typed on the quick page); the pixels of the preview
and of a window shown for it in the theme's colors while the builder and its title bar keep theirs; a rejected part reported; an
image used by a part; a theme file saved, opened again and accepted by `Application.SetTheme(path)`. It prints one
line per check and exits with the number of failures; CI runs it after the build.

```bash
WINFORMS_NT_PLATFORM=headless dotnet run --project samples/ThemeBuilder -c Release -- --selftest
```

## Pictures

The pictures are rendered headless:

```bash
WINFORMS_NT_PLATFORM=headless dotnet run --project samples/ThemeBuilder -c Release -- --shots docs/images/theme-builder
```
