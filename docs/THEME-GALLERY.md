# Theme gallery

Every built-in theme on one page of Windows Forms controls: buttons (default, hot, disabled, toggles, flat, popup,
with an image), check boxes and radio buttons (standard, toggle switches, flat and popup), text boxes (placeholder, password, read-only), combo boxes, a date
picker and up-down boxes, a calendar, track bar and progress bar, group box and panel, a tool strip; on the right a menu
bar with its File menu open, a tree, tabs, a list box and a list view, a data grid, and WinForms-NT's modern controls
(chips, a segmented button, a sparkline, a meter bar, a stepper). The icons are dark line art, as most application
icons: in the dark themes they are drawn adapted ([THEMES.md](THEMES.md#icons-on-dark-themes)).

The page is the sample `samples/ThemeGallery`, with a theme picker in its status bar:

```bash
dotnet run --project samples/ThemeGallery -- --theme bootstrap-dark
```

The pictures are rendered headless, every built-in theme in one run (`--theme` for one, `--scale` for high DPI): the
"Hovered" button hot, the File menu open. Each window is shown with its frame and, as on a desktop, the drop shadows of
the window and its menu (the headless platform has no compositor, so the sample composes them):

```bash
WINFORMS_NT_PLATFORM=headless dotnet run --project samples/ThemeGallery -c Release -- --shots docs/images/theme-gallery
```

Contents: [Windows 11](#windows-11), [Classic](#classic), [Bootstrap](#bootstrap), [React](#react), [macOS](#macos), [GNOME](#gnome), [Android](#android), [iOS](#ios), [Neumorphic](#neumorphic).

## Windows 11

The default theme: Windows 11, with a Mica-like caption, Fluent menus and scroll bars, and the Windows control metrics, so designer layouts are unchanged. `windows11-dark` is the .NET dark palette (`Application.SetColorMode(SystemColorMode.Dark)` selects it).

### windows11-light

![windows11-light](images/theme-gallery/windows11-light.png)

### windows11-dark

![windows11-dark](images/theme-gallery/windows11-dark.png)

## Classic

Windows 2000 classic: 3D raised buttons, sunken fields, the gradient blue caption, square corners.

![classic](images/theme-gallery/classic.png)

## Bootstrap

Bootstrap 5 colors (primary #0D6EFD, filled check boxes and radio buttons) on the shapes of `react-light`; `bootstrap-dark` is the Bootstrap 5.3 dark color mode.

### bootstrap-light

![bootstrap-light](images/theme-gallery/bootstrap-light.png)

### bootstrap-dark

![bootstrap-dark](images/theme-gallery/bootstrap-dark.png)

## React

The look of a modern React component library (shadcn/ui style): zinc palette, 1 px borders, rounded corners, a monochrome primary, thin rounded scroll bars.

### react-light

![react-light](images/theme-gallery/react-light.png)

### react-dark

![react-dark](images/theme-gallery/react-dark.png)

## macOS

macOS (Sonoma/Sequoia) Aqua: traffic light buttons and a centered bold title, the blue accent on checks, radio buttons, the default button and the pop-up chevrons.

### macos-light

![macos-light](images/theme-gallery/macos-light.png)

### macos-dark

![macos-dark](images/theme-gallery/macos-dark.png)

## GNOME

GNOME Adwaita (libadwaita): a header bar with a centered bold title and round buttons, flat filled buttons, the #3584E4 accent.

### gnome-light

![gnome-light](images/theme-gallery/gnome-light.png)

### gnome-dark

![gnome-dark](images/theme-gallery/gnome-dark.png)

## Android

Material Design 3 (Android 14/15), the M3 baseline scheme: pill buttons, outlined text fields, primary #6750A4 (#D0BCFF in the dark scheme).

### android-light

![android-light](images/theme-gallery/android-light.png)

### android-dark

![android-dark](images/theme-gallery/android-dark.png)

## iOS

iOS 26 / UIKit: systemBlue, tinted buttons with a filled default button, rounded text fields, round checkmark check boxes, segmented-control tabs.

### ios-light

![ios-light](images/theme-gallery/ios-light.png)

### ios-dark

![ios-dark](images/theme-gallery/ios-dark.png)

## Neumorphic

Neumorphism (soft UI): one matte surface lit from the top left. Raised parts can be pressed, inset parts hold content or state; an orange accent. Text does not rely on the shadows: its contrast is at least 4.5:1.

### neumorphic-light

![neumorphic-light](images/theme-gallery/neumorphic-light.png)

### neumorphic-dark

![neumorphic-dark](images/theme-gallery/neumorphic-dark.png)
