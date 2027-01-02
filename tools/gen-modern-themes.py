# Generates the react, bootstrap, macos, gnome, android and ios light/dark built-in themes (palettes kept consistent).
import json, os
out = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'src', 'System.Windows.Forms', 'NT', 'Theming', 'Themes')

# Palette keys shared by the four themes (system colors + named colors used by the parts).
def system(control, window, text, gray, border, borderStrong, borderStronger, highlight, highlightText,
           info, infoText, caption, captionText, captionInactiveText, desktop, workspace):
    return {
        "ActiveBorder": border, "ActiveCaption": caption, "ActiveCaptionText": captionText,
        "AppWorkspace": workspace, "Control": control, "ControlDark": border, "ControlDarkDark": borderStronger,
        "ControlLight": borderStrong if False else control, "ControlLightLight": window, "ControlText": text,
        "Desktop": desktop, "GrayText": gray, "Highlight": highlight, "HighlightText": highlightText,
        "HotTrack": highlight, "InactiveBorder": border, "InactiveCaption": caption,
        "InactiveCaptionText": captionInactiveText, "Info": info, "InfoText": infoText, "Menu": window,
        "MenuText": text, "ScrollBar": control, "Window": window, "WindowFrame": border, "WindowText": text,
        "ButtonFace": control, "ButtonHighlight": window, "ButtonShadow": borderStrong,
        "GradientActiveCaption": caption, "GradientInactiveCaption": caption, "MenuBar": control,
        "MenuHighlight": highlight,
    }

themes = {}

# ------------------------------------------------------------------ react-light (zinc, shadcn/ui-like)
p = system(control="#FAFAFA", window="#FFFFFF", text="#09090B", gray="#A1A1AA", border="#E4E4E7",
           borderStrong="#D4D4D8", borderStronger="#A1A1AA", highlight="#2563EB", highlightText="#FFFFFF",
           info="#18181B", infoText="#FAFAFA", caption="#FFFFFF", captionText="#09090B",
           captionInactiveText="#A1A1AA", desktop="#F4F4F5", workspace="#F4F4F5")
p.update({
    "Accent": "#18181B", "AccentDark": "#09090B", "AccentLight": "#F4F4F5", "AccentHover": "#F4F4F5",
    "Muted": "#F4F4F5", "MutedText": "#71717A", "Ring": "#A1A1AA",

    "Button.Face": "#FFFFFF", "Button.Border": "#E4E4E7", "Button.HotFace": "#F4F4F5", "Button.HotBorder": "#E4E4E7",
    "Button.PressedFace": "#E4E4E7", "Button.PressedBorder": "#D4D4D8", "Button.DisabledFace": "#FAFAFA",
    "Button.DisabledBorder": "#F4F4F5", "Button.Text": "#09090B", "Button.DisabledText": "#A1A1AA",
    "Button.DefaultFace": "#18181B", "Button.DefaultBorder": "#18181B", "Button.DefaultText": "#FAFAFA",
    "Button.DefaultHotFace": "#27272A",

    # The modern up-down and scroll buttons of ControlPaint (DrawModernControlButton), from the theme's buttons.
    "ModernButton.Face": "@Button.Face", "ModernButton.HotFace": "@Button.HotFace",
    "ModernButton.PressedFace": "@Button.PressedFace", "ModernButton.DisabledFace": "@Button.DisabledFace",
    "ModernButton.Border": "@Button.Border", "ModernButton.HotBorder": "@Button.HotBorder",
    "ModernButton.PressedBorder": "@Button.PressedBorder", "ModernButton.DisabledBorder": "@Button.DisabledBorder",
    "ModernButton.Glyph": "@ComboBox.Glyph", "ModernButton.GlyphDisabled": "@ComboBox.GlyphDisabled",
    # The .NET 11 modern fields (VisualStylesMode.Net11) when disabled, from the theme's disabled edit colors.
    "Field.DisabledSurface": "@Button.DisabledFace", "Field.DisabledBorder": "@Edit.BorderDisabled",
    "Field.DisabledBorderStrong": "@Edit.Border", "Field.DisabledText": "@GrayText",

    "Check.Fill": "#FFFFFF", "Check.Border": "#18181B", "Check.Glyph": "#FAFAFA", "Check.HotBorder": "#18181B",
    "Check.HotGlyph": "#FAFAFA", "Check.PressedFill": "#F4F4F5", "Check.PressedBorder": "#18181B",
    "Check.PressedGlyph": "#FAFAFA", "Check.DisabledFill": "#FAFAFA", "Check.DisabledBorder": "#D4D4D8",
    "Check.DisabledGlyph": "#FAFAFA",
    "Check.CheckedFill": "#18181B", "Check.CheckedBorder": "#18181B", "Check.CheckedHotFill": "#27272A",
    "Check.CheckedDisabledFill": "#D4D4D8",
    "Radio.CheckedFill": "#FFFFFF", "Radio.CheckedBorder": "#18181B", "Radio.Dot": "#18181B",
    "Radio.DisabledDot": "#D4D4D8",

    "GroupBox.Border": "#E4E4E7", "GroupBox.Text": "#09090B",

    "Edit.Fill": "@Window", "Edit.ReadOnlyFill": "#FAFAFA", "Edit.Border": "#E4E4E7", "Edit.BorderHot": "#D4D4D8",
    "Edit.BorderFocused": "#A1A1AA", "Edit.BorderDisabled": "#F4F4F5",
    "ComboBox.Glyph": "#71717A", "ComboBox.GlyphDisabled": "#D4D4D8",

    "ScrollBar.Track": "@Control", "ScrollBar.Thumb": "#D4D4D8", "ScrollBar.ThumbHot": "#A1A1AA",
    "ScrollBar.ThumbPressed": "#71717A", "ScrollBar.Arrow": "#A1A1AA", "ScrollBar.ArrowDisabled": "#E4E4E7",
    "ScrollBar.ArrowHotBack": "#F4F4F5", "ScrollBar.ArrowPressedBack": "#E4E4E7", "ScrollBar.ArrowPressed": "#09090B",

    "Progress.Track": "#F4F4F5", "Progress.Border": "#F4F4F5", "Progress.Fill": "#18181B",
    "Progress.Error": "#EF4444", "Progress.Paused": "#EAB308",

    "TrackBar.Track": "#E4E4E7", "TrackBar.TrackBorder": "#E4E4E7", "TrackBar.Fill": "#18181B",
    "TrackBar.ThumbFill": "#FFFFFF", "TrackBar.ThumbBorder": "#18181B", "TrackBar.ThumbHotFill": "#F4F4F5",
    "TrackBar.ThumbPressedFill": "#E4E4E7", "TrackBar.ThumbDisabledFill": "#F4F4F5",
    "TrackBar.ThumbDisabledBorder": "#D4D4D8", "TrackBar.Tick": "#D4D4D8",
    "TrackBar.Thumb": "#18181B", "TrackBar.ThumbHot": "#18181B", "TrackBar.ThumbPressed": "#18181B",
    "TrackBar.ThumbDisabled": "#D4D4D8",

    "Tab.Face": "#F4F4F5", "Tab.Border": "#E4E4E7", "Tab.HotFace": "#FAFAFA", "Tab.HotBorder": "#E4E4E7",
    "Tab.SelectedFace": "#FFFFFF", "Tab.Pane": "#FFFFFF", "Tab.Text": "#71717A", "Tab.SelectedText": "#09090B",

    "Header.Face": "@Window", "Header.Separator": "#E4E4E7", "Header.HotFace": "#F4F4F5",
    "Header.HotBorder": "#E4E4E7", "Header.PressedFace": "#E4E4E7", "Header.SortArrow": "#71717A",
    "Header.Text": "#71717A",

    "Item.HotFace": "#F4F4F5", "Item.SelectedFace": "#E4E4E7", "Item.SelectedBorder": "#E4E4E7",
    "Item.SelectedNoFocusFace": "#F4F4F5", "Item.SelectedText": "#09090B",

    "TreeView.Glyph": "#A1A1AA", "TreeView.GlyphOpened": "#09090B", "TreeView.GlyphHot": "#09090B",

    "Status.Face": "@Control", "Status.Gripper": "#D4D4D8",

    "ToolTip.Fill": "#18181B", "ToolTip.Border": "#18181B", "ToolTip.Text": "#FAFAFA",
    "ToolTip.CloseHot": "#3F3F46", "ToolTip.ClosePressed": "#52525B", "ToolTip.InfoIcon": "#3B82F6",
    "ToolTip.WarningIcon": "#EAB308", "ToolTip.WarningIconGlyph": "#000000", "ToolTip.ErrorIcon": "#EF4444",
    "ToolTip.IconGlyph": "#FFFFFF",

    "Menu.Fill": "#FFFFFF", "Menu.Border": "#E4E4E7", "Menu.HotFace": "#F4F4F5", "Menu.HotText": "#09090B",
    "Menu.Separator": "#E4E4E7", "Menu.Glyph": "#09090B",

    "Toolbar.HotFace": "#F4F4F5", "Toolbar.HotBorder": "#F4F4F5", "Toolbar.PressedFace": "#E4E4E7",
    "Toolbar.PressedBorder": "#E4E4E7",

    "Window.Border.Active": "#D4D4D8", "Window.Border.Inactive": "#E4E4E7", "Window.Caption.Back": "#FFFFFF",
    "Window.Caption.BackInactive": "@Window.Caption.Back",
    "Window.Caption.Text": "#09090B", "Window.Caption.TextInactive": "#A1A1AA",
    "Window.Button.Glyph": "@Window.Caption.Text", "Window.Button.GlyphInactive": "#A1A1AA",
    "Window.Button.GlyphDisabled": "#D4D4D8", "Window.Button.HotFace": "#F4F4F5",
    "Window.Button.PressedFace": "#E4E4E7", "Window.CloseButton.HotFace": "#EF4444",
    "Window.CloseButton.PressedFace": "#DC2626", "Window.CloseButton.HotGlyph": "#FFFFFF",
})

def keys(cls, part, states):
    return ", ".join(f"{cls}/{part}/{s}" for s in states)

thumb = lambda fill, border: {"shape": "none", "glyph": None, "layers": [
    {"shape": "ellipse", "size": [13, 13], "fixedSize": True, "fill": fill, "border": border, "borderWidth": 2}]}
trackbar_thumbs = [3, 4, 5, 6, 7, 8]

parts = {
    # Push buttons: rounded, flat; the default button is filled with the primary color.
    "BUTTON/1": {"radius": 6},
    "BUTTON/1/5, BUTTON/1/6": {"fill": "@Button.DefaultFace", "border": "@Button.DefaultBorder", "textColor": "@Button.DefaultText", "layers": []},
    # Check boxes: rounded; checked = filled with the primary color.
    "BUTTON/3": {"radius": 3, "glyphThickness": 1.8},
    keys("BUTTON", 3, [5, 6, 7, 9, 10, 11, 13, 14, 15]): {"fill": "@Check.CheckedFill", "border": "@Check.CheckedBorder", "glyphColor": "@Check.Glyph"},
    keys("BUTTON", 3, [6, 10, 14]): {"fill": "@Check.CheckedHotFill", "border": "@Check.CheckedHotFill"},
    keys("BUTTON", 3, [8, 12, 16]): {"fill": "@Check.CheckedDisabledFill", "border": "@Check.CheckedDisabledFill", "glyphColor": "@Check.DisabledGlyph"},
    keys("BUTTON", 3, [5, 6, 7, 8, 13, 14, 15, 16]): {"glyphSize": 9},
    keys("BUTTON", 3, [9, 10, 11, 12]): {"glyph": "dash", "glyphSize": 7, "glyphThickness": 2},
    # Radio buttons.
    keys("BUTTON", 2, [5, 6, 7]): {"fill": "@Radio.CheckedFill", "border": "@Radio.CheckedBorder", "glyphColor": "@Radio.Dot", "glyphSize": 6},
    "BUTTON/2/8": {"glyphColor": "@Radio.DisabledDot", "glyphSize": 6},
    "BUTTON/4": {"radius": 6},
    "BUTTON/5": {"radius": 6},

    "EDIT/1, EDIT/3, EDIT/4, EDIT/5, EDIT/6": {"radius": 4},
    "COMBOBOX/4": {"radius": 4},
    "COMBOBOX/5": {"radius": 6},
    "COMBOBOX/1, COMBOBOX/6, COMBOBOX/7": {"glyphThickness": 1.4},

    # Scroll bars: thin rounded thumbs that grow when hot, chevron arrows.
    "SCROLLBAR/1": {"glyphSize": 7, "radius": 4, "inset": [1, 1, 1, 1], "glyphThickness": 1.4},
    keys("SCROLLBAR", 1, [1, 2, 3, 4, 17]): {"glyph": "chevronUp"},
    keys("SCROLLBAR", 1, [5, 6, 7, 8, 18]): {"glyph": "chevronDown"},
    keys("SCROLLBAR", 1, [9, 10, 11, 12, 19]): {"glyph": "chevronLeft"},
    keys("SCROLLBAR", 1, [13, 14, 15, 16, 20]): {"glyph": "chevronRight"},
    "SCROLLBAR/2": {"inset": [1, 5, 1, 5], "radius": 4},
    "SCROLLBAR/3": {"inset": [5, 1, 5, 1], "radius": 4},
    "SCROLLBAR/2/2, SCROLLBAR/2/3": {"inset": [1, 4, 1, 4]},
    "SCROLLBAR/3/2, SCROLLBAR/3/3": {"inset": [4, 1, 4, 1]},
    "SCROLLBAR/4/3, SCROLLBAR/5/3, SCROLLBAR/6/3, SCROLLBAR/7/3": {"fill": "@ScrollBar.Track"},

    "SPIN, PAGE": {"border": None, "fill": None, "glyphColor": "@ComboBox.Glyph", "glyphThickness": 1.3, "radius": 3},
    "SPIN/1, PAGE/1": {"glyph": "chevronUp"},
    "SPIN/2, PAGE/2": {"glyph": "chevronDown"},
    "SPIN/3, PAGE/3": {"glyph": "chevronRight"},
    "SPIN/4, PAGE/4": {"glyph": "chevronLeft"},
    "SPIN/0/2, PAGE/0/2": {"fill": "@Button.HotFace", "border": None},
    "SPIN/0/3, PAGE/0/3": {"fill": "@Button.PressedFace", "border": None},
    "SPIN/0/4, PAGE/0/4": {"fill": None, "border": None},

    "PROGRESS": {"border": None, "radius": 4, "integers": {"ProgressChunkSize": 8, "ProgressSpaceSize": 0}},
    "PROGRESS/3, PROGRESS/4, PROGRESS/5, PROGRESS/6": {"radius": 4},

    "TRACKBAR/1, TRACKBAR/2": {"border": None, "radius": 2},
    ", ".join(f"TRACKBAR/{t}" for t in trackbar_thumbs): thumb("@TrackBar.ThumbFill", "@TrackBar.ThumbBorder"),
    ", ".join(f"TRACKBAR/{t}/2" for t in trackbar_thumbs): thumb("@TrackBar.ThumbHotFill", "@TrackBar.ThumbBorder"),
    ", ".join(f"TRACKBAR/{t}/3" for t in trackbar_thumbs): thumb("@TrackBar.ThumbPressedFill", "@TrackBar.ThumbBorder"),
    ", ".join(f"TRACKBAR/{t}/5" for t in trackbar_thumbs): thumb("@TrackBar.ThumbDisabledFill", "@TrackBar.ThumbDisabledBorder"),

    "TAB": {"textColor": "@Tab.Text"},
    "TAB/0/3": {"textColor": "@Tab.SelectedText"},
    "TAB/9": {"radius": 6},
    "HEADER": {"textColor": "@Header.Text"},
    "HEADER/0/2, HEADER/0/5, HEADER/0/8, HEADER/0/3, HEADER/0/6, HEADER/0/9": {"borderSides": "right", "border": "@Header.Separator"},

    "LISTVIEW/1, TREEVIEW/1": {"radius": 4},
    "LISTVIEW/1/3, TREEVIEW/1/3, LISTVIEW/1/6, TREEVIEW/1/6": {"textColor": "@Item.SelectedText"},

    "TOOLTIP": {"radius": 6},
    "TOOLTIP/3": {"radius": 8},

    "MENU/14": {"radius": 4, "inset": [3, 0, 3, 0]},
    "MENU/14/2": {"textColor": "@Menu.HotText"},
    "MENU/1/2": {"textColor": "@Menu.HotText"},
    "TOOLBAR, MENUBAND/1": {"radius": 6},
}

# Theme animations (docs/THEMES.md, Animations): CSS animation shorthands played when windows open.
no_animations = {"Form.Show": "none", "Menu.Open": "none", "Dropdown.Open": "none", "ToolTip.Show": "none",
                 "Form.Close": "none", "Menu.Close": "none", "Dropdown.Close": "none", "ToolTip.Hide": "none"}
# macOS: windows grow in slightly, menus and pop-ups appear with a short fade.
mac_animations = {"Form.Show": "zoom-in 200ms ease-out", "Menu.Open": "fade-in 100ms ease-out",
                  "Dropdown.Open": "fade-in 100ms ease-out", "ToolTip.Show": "fade-in 150ms ease-out",
                  # Closing (on a ghost of the window): windows shrink out, menus fade.
                  "Form.Close": "zoom-out 200ms ease-in", "Menu.Close": "fade-out 200ms ease-in", "Dropdown.Close": "fade-out 150ms ease-in", "ToolTip.Hide": "fade-out 100ms ease-in"}
# GNOME Shell / libadwaita: windows zoom in, popovers fade in.
gnome_animations = {"Form.Show": "zoom-in 200ms ease-out", "Menu.Open": "fade-in 150ms ease-out",
                    "Dropdown.Open": "fade-in 150ms ease-out", "ToolTip.Show": "fade-in 100ms ease-out",
                    "Form.Close": "zoom-out 200ms ease-in", "Menu.Close": "fade-out 100ms ease-in", "Dropdown.Close": "fade-out 100ms ease-in", "ToolTip.Hide": "fade-out 100ms ease-in"}
# Material 3 motion: emphasized decelerate (0.05, 0.7, 0.1, 1) for things entering, short fades for menus.
android_animations = {"Form.Show": "slide-in-up-subtle 300ms cubic-bezier(0.05, 0.7, 0.1, 1)",
                      "Menu.Open": "fade-in 150ms cubic-bezier(0.05, 0.7, 0.1, 1)",
                      "Dropdown.Open": "slide-in-down-subtle 200ms cubic-bezier(0.05, 0.7, 0.1, 1)",
                      "ToolTip.Show": "fade-in 150ms ease-out",
                      # Emphasized accelerate (0.3, 0, 0.8, 0.15) for things leaving.
                      "Form.Close": "slide-out-down-subtle 200ms cubic-bezier(0.3, 0, 0.8, 0.15)", "Menu.Close": "fade-out 100ms linear", "Dropdown.Close": "slide-out-up-subtle 150ms cubic-bezier(0.3, 0, 0.8, 0.15)", "ToolTip.Hide": "fade-out 75ms linear"}
# UIKit: sheets slide up with the iOS sheet curve, context menus pop with a spring.
ios_animations = {"Form.Show": "slide-in-up 350ms cubic-bezier(0.32, 0.72, 0, 1)", "Menu.Open": "zoom-in 250ms spring(300, 22)",
                  "Dropdown.Open": "fade-in 200ms ease-out", "ToolTip.Show": "fade-in 200ms ease-out",
                  "Form.Close": "slide-out-down 300ms cubic-bezier(0.32, 0.72, 0, 1)", "Menu.Close": "zoom-out 200ms ease-in", "Dropdown.Close": "fade-out 150ms ease-in", "ToolTip.Hide": "fade-out 150ms ease-in"}

# ------------------------------------------------------------------ toggle switches (ToggleSwitch)
# The Switch.* colors of every theme; doc() puts them after the check box colors.
switch_palettes = {
    "react-light": {
        "Switch.Fill": "#E4E4E7", "Switch.Border": "#E4E4E7", "Switch.Thumb": "#FFFFFF", "Switch.HotFill": "#E4E4E7",
        "Switch.HotThumb": "#FFFFFF", "Switch.PressedFill": "#D4D4D8", "Switch.DisabledFill": "#F2F2F3",
        "Switch.DisabledBorder": "#F2F2F3", "Switch.DisabledThumb": "#FFFFFF", "Switch.OnFill": "#18181B",
        "Switch.OnHotFill": "#27272A", "Switch.OnPressedFill": "#3F3F46", "Switch.OnThumb": "#FFFFFF",
        "Switch.OnDisabledFill": "#8C8C8D", "Switch.OnDisabledThumb": "#FFFFFF"},
    "react-dark": {
        "Switch.Fill": "#27272A", "Switch.Border": "#27272A", "Switch.Thumb": "#FAFAFA", "Switch.HotFill": "#3F3F46",
        "Switch.HotThumb": "#FAFAFA", "Switch.PressedFill": "#3F3F46", "Switch.DisabledFill": "#18181A",
        "Switch.DisabledBorder": "#18181A", "Switch.DisabledThumb": "#828283", "Switch.OnFill": "#FAFAFA",
        "Switch.OnHotFill": "#E4E4E7", "Switch.OnPressedFill": "#D4D4D8", "Switch.OnThumb": "#18181B",
        "Switch.OnDisabledFill": "#828283", "Switch.OnDisabledThumb": "#111113"},
    "bootstrap-light": {
        "Switch.Fill": "#FFFFFF", "Switch.Border": "#BFBFBF", "Switch.Thumb": "#BFBFBF", "Switch.HotFill": "#FFFFFF",
        "Switch.HotBorder": "#86B7FE", "Switch.HotThumb": "#86B7FE", "Switch.PressedFill": "#E6E6E6",
        "Switch.DisabledFill": "#FFFFFF", "Switch.DisabledBorder": "#DFDFDF", "Switch.DisabledThumb": "#DFDFDF",
        "Switch.OnFill": "#0D6EFD", "Switch.OnHotFill": "#0D6EFD", "Switch.OnPressedFill": "#0B5ED7",
        "Switch.OnThumb": "#FFFFFF", "Switch.OnDisabledFill": "#86B7FE", "Switch.OnDisabledThumb": "#FFFFFF"},
    "bootstrap-dark": {
        "Switch.Fill": "#212529", "Switch.Border": "#424649", "Switch.Thumb": "#585B5E", "Switch.HotFill": "#212529",
        "Switch.HotBorder": "#86B7FE", "Switch.HotThumb": "#86B7FE", "Switch.PressedFill": "#2B3035",
        "Switch.DisabledFill": "#212529", "Switch.DisabledBorder": "#323639", "Switch.DisabledThumb": "#3C4043",
        "Switch.OnFill": "#0D6EFD", "Switch.OnHotFill": "#0D6EFD", "Switch.OnPressedFill": "#0B5ED7",
        "Switch.OnThumb": "#FFFFFF", "Switch.OnDisabledFill": "#174A93", "Switch.OnDisabledThumb": "#ADB5BD"},
    "macos-light": {
        "Switch.Fill": "#E1E1E3", "Switch.Border": "#D3D3D5", "Switch.Thumb": "#FFFFFF",
        "Switch.ThumbBorder": "#00000026", "Switch.HotFill": "#E1E1E3", "Switch.HotThumb": "#FFFFFF",
        "Switch.PressedFill": "#D6D6D8", "Switch.DisabledFill": "#F0F0F2", "Switch.DisabledBorder": "#E6E6E8",
        "Switch.DisabledThumb": "#FFFFFF", "Switch.OnFill": "#007AFF", "Switch.OnHotFill": "#007AFF",
        "Switch.OnPressedFill": "#0A63E0", "Switch.OnThumb": "#FFFFFF", "Switch.OnDisabledFill": "#B3D7FF",
        "Switch.OnDisabledThumb": "#FFFFFF"},
    "macos-dark": {
        "Switch.Fill": "#4A4A4C", "Switch.Border": "#58585A", "Switch.Thumb": "#E4E4E4",
        "Switch.ThumbBorder": "#00000040", "Switch.HotFill": "#4A4A4C", "Switch.HotThumb": "#E4E4E4",
        "Switch.PressedFill": "#58585A", "Switch.DisabledFill": "#323234", "Switch.DisabledBorder": "#3A3A3C",
        "Switch.DisabledThumb": "#5C5C5E", "Switch.OnFill": "#0A84FF", "Switch.OnHotFill": "#0A84FF",
        "Switch.OnPressedFill": "#409CFF", "Switch.OnThumb": "#FFFFFF", "Switch.OnDisabledFill": "#0A3D73",
        "Switch.OnDisabledThumb": "#8A8A8A"},
    "gnome-light": {
        "Switch.Fill": "#DCDCDD", "Switch.Border": "#DCDCDD", "Switch.Thumb": "#FFFFFF",
        "Switch.ThumbBorder": "#0000001F", "Switch.HotFill": "#D1D1D2", "Switch.HotThumb": "#FFFFFF",
        "Switch.PressedFill": "#BCBCBE", "Switch.DisabledFill": "#EBEBEC", "Switch.DisabledBorder": "#EBEBEC",
        "Switch.DisabledThumb": "#FFFFFF", "Switch.OnFill": "#3584E4", "Switch.OnHotFill": "#4A90E7",
        "Switch.OnPressedFill": "#2A6CC0", "Switch.OnThumb": "#FFFFFF", "Switch.OnDisabledFill": "#9AC2F2",
        "Switch.OnDisabledThumb": "#FFFFFF"},
    "gnome-dark": {
        "Switch.Fill": "#454545", "Switch.Border": "#454545", "Switch.Thumb": "#FFFFFF",
        "Switch.ThumbBorder": "#00000040", "Switch.HotFill": "#505050", "Switch.HotThumb": "#FFFFFF",
        "Switch.PressedFill": "#606060", "Switch.DisabledFill": "#343434", "Switch.DisabledBorder": "#343434",
        "Switch.DisabledThumb": "#919191", "Switch.OnFill": "#3584E4", "Switch.OnHotFill": "#4A90E7",
        "Switch.OnPressedFill": "#2A6CC0", "Switch.OnThumb": "#FFFFFF", "Switch.OnDisabledFill": "#2A4466",
        "Switch.OnDisabledThumb": "#919191"},
    "android-light": {
        "Switch.Fill": "#E6E0E9", "Switch.Border": "#79747E", "Switch.Thumb": "#79747E", "Switch.HotFill": "#E6E0E9",
        "Switch.HotThumb": "#49454F", "Switch.PressedFill": "#E6E0E9", "Switch.DisabledFill": "#F8F1F9",
        "Switch.DisabledBorder": "#E3DDE4", "Switch.DisabledThumb": "#A8A3AA", "Switch.OnFill": "#6750A4",
        "Switch.OnHotFill": "#6750A4", "Switch.OnPressedFill": "#6750A4", "Switch.OnThumb": "#FFFFFF",
        "Switch.OnHotThumb": "#EADDFF", "Switch.OnDisabledFill": "#E3DDE4", "Switch.OnDisabledThumb": "#FEF7FF"},
    "android-dark": {
        "Switch.Fill": "#36343B", "Switch.Border": "#938F99", "Switch.Thumb": "#938F99", "Switch.HotFill": "#36343B",
        "Switch.HotThumb": "#CAC4D0", "Switch.PressedFill": "#36343B", "Switch.DisabledFill": "#211F24",
        "Switch.DisabledBorder": "#3A383D", "Switch.DisabledThumb": "#5B585E", "Switch.OnFill": "#D0BCFF",
        "Switch.OnHotFill": "#D0BCFF", "Switch.OnPressedFill": "#D0BCFF", "Switch.OnThumb": "#381E72",
        "Switch.OnHotThumb": "#4F378B", "Switch.OnDisabledFill": "#3A383D", "Switch.OnDisabledThumb": "#141218"},
    "ios-light": {
        "Switch.Fill": "#E9E9EA", "Switch.Border": "#E9E9EA", "Switch.Thumb": "#FFFFFF",
        "Switch.ThumbBorder": "#0000001A", "Switch.HotFill": "#E9E9EA", "Switch.HotThumb": "#FFFFFF",
        "Switch.PressedFill": "#DCDCDE", "Switch.DisabledFill": "#E4E4E7", "Switch.DisabledBorder": "#E4E4E7",
        "Switch.DisabledThumb": "#FFFFFF", "Switch.OnFill": "#34C759", "Switch.OnHotFill": "#34C759",
        "Switch.OnPressedFill": "#2DB04E", "Switch.OnThumb": "#FFFFFF", "Switch.OnDisabledFill": "#9AE3AC",
        "Switch.OnDisabledThumb": "#FFFFFF"},
    "ios-dark": {
        "Switch.Fill": "#39393D", "Switch.Border": "#39393D", "Switch.Thumb": "#FFFFFF",
        "Switch.ThumbBorder": "#00000033", "Switch.HotFill": "#39393D", "Switch.HotThumb": "#FFFFFF",
        "Switch.PressedFill": "#48484C", "Switch.DisabledFill": "#1D1D1F", "Switch.DisabledBorder": "#1D1D1F",
        "Switch.DisabledThumb": "#808080", "Switch.OnFill": "#30D158", "Switch.OnHotFill": "#30D158",
        "Switch.OnPressedFill": "#2AB94D", "Switch.OnThumb": "#FFFFFF", "Switch.OnDisabledFill": "#19682C",
        "Switch.OnDisabledThumb": "#808080"},
}

def switch_parts(track, margin, thumb, thumb_on=None, thumb_pressed=None, thumb_on_pressed=None, border_width=None, thumb_border=False):
    """The shape of the switch: the track's size, the thumb's inset in it and the thumb's size (off, on, pressed)."""
    thumb_on = thumb_on or thumb
    square = lambda size: {"size": [size, size]}
    rail = {"size": list(track), "contentMargins": [margin] * 4}
    if border_width:
        rail["borderWidth"] = border_width
    return {
        **({"TOGGLESWITCH/2": {"border": "@Switch.ThumbBorder"}} if thumb_border else {}),
        "TOGGLESWITCH/1": rail,
        "TOGGLESWITCH/2, TOGGLESWITCH/2/1, TOGGLESWITCH/2/4": square(thumb),
        "TOGGLESWITCH/2/2": square(thumb),
        "TOGGLESWITCH/2/3": square(thumb_pressed or thumb),
        "TOGGLESWITCH/2/5, TOGGLESWITCH/2/8": square(thumb_on),
        "TOGGLESWITCH/2/6": square(thumb_on),
        "TOGGLESWITCH/2/7": square(thumb_on_pressed or thumb_on),
    }

# The dark themes derive from the light ones and only replace the colors.
switch_shapes = {
    "react-light": switch_parts((28, 16), 2, 12),
    "bootstrap-light": switch_parts((28, 14), 2, 10),
    "macos-light": switch_parts((32, 18), 1, 16, thumb_border=True),
    "gnome-light": switch_parts((36, 20), 3, 14, thumb_border=True),
    "android-light": switch_parts((36, 22), 3, 10, thumb_on=16, thumb_pressed=16, thumb_on_pressed=18, border_width=2),
    "ios-light": switch_parts((40, 24), 2, 20, thumb_border=True),
}
switch_metrics = {name: {"ToggleSwitch.TextGap": 6, "ToggleSwitch.Duration": duration}
                  for name, duration in [("macos-light", 200), ("gnome-light", 200), ("android-light", 200), ("ios-light", 250)]}

def doc(name, base, dark, info, palette, parts=None, metrics=None, header="", animations=None):
    if name in switch_palettes:
        palette = dict(palette)
        after = list(palette).index("Check.DisabledGlyph") + 1
        entries = list(palette.items())
        palette = dict(entries[:after] + list(switch_palettes[name].items()) + entries[after:])
    if name in switch_shapes:
        parts = {**switch_shapes[name], **(parts or {})}
    if name in switch_metrics:
        metrics = {**switch_metrics[name], **(metrics or {})}
    d = {"name": name, "base": base, "dark": dark, "info": info, "palette": palette}
    if animations:
        d["animations"] = animations
    if metrics:
        d["metrics"] = metrics
    if parts:
        d["parts"] = parts
    body = json.dumps(d, indent=2, ensure_ascii=False)
    for part, style in switch_shapes.get(name, {}).items():
        # One line each.
        entry = json.dumps({part: style}, indent=2)[4:-2].replace("\n", "\n  ")
        body = body.replace(entry, json.dumps({part: style})[1:-1])
    text = "// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.\n//\n" + "".join(f"// {l}\n" for l in header.strip().splitlines()) + body + "\n"
    with open(os.path.join(out, name + ".json"), "w") as f:
        f.write(text)

doc("react-light", "windows11-light", False,
    {"ColorScheme": "Light", "DisplayName": "React (light)", "Description": "WinForms-NT built-in theme: the look of modern React component libraries (zinc palette, rounded corners)."},
    p, parts, {
        # Not the Windows 11 chrome of the base theme: the Windows 10 non-client metrics, square corners, classic
        # scroll bars (docs/THEMES.md, Window chrome metrics).
        "Window.CaptionHeight": 30, "Window.ToolCaptionHeight": 30, "Window.ToolCaptionButtonWidth": 30,
        "Window.CaptionButtonGlyphRadius": 0, "Window.CaptionTitleGap": 6, "Window.CornerRadius": 0,
        "ScrollBar.Fluent": 0, "Menu.Fluent": 0, "Menu.CornerRadius": 0, "Text.ClearType": 0, "Text.EnhancedContrast": 0,
        "ToolTip.Radius": 6, "Balloon.Radius": 8},
    header="""The built-in "react-light" theme: the look of modern React component libraries (shadcn/ui style: a zinc
palette, 1 px borders, rounded corners, a monochrome primary color). Same metrics as windows11-light, so
layouts do not change. The parts (shapes) are defined here; react-dark, bootstrap-light and bootstrap-dark derive
from this theme and only replace the palette.""", animations=no_animations)
base_palette = p

# ------------------------------------------------------------------ react-dark
d = system(control="#09090B", window="#111113", text="#FAFAFA", gray="#71717A", border="#27272A",
           borderStrong="#3F3F46", borderStronger="#52525B", highlight="#2563EB", highlightText="#FFFFFF",
           info="#FAFAFA", infoText="#18181B", caption="#09090B", captionText="#FAFAFA",
           captionInactiveText="#71717A", desktop="#000000", workspace="#18181B")
d.update({
    "Accent": "#FAFAFA", "AccentDark": "#E4E4E7", "AccentLight": "#27272A", "AccentHover": "#27272A",
    "Muted": "#27272A", "MutedText": "#A1A1AA", "Ring": "#71717A",
    "Button.Face": "#09090B", "Button.Border": "#27272A", "Button.HotFace": "#27272A", "Button.HotBorder": "#27272A",
    "Button.PressedFace": "#3F3F46", "Button.PressedBorder": "#3F3F46", "Button.DisabledFace": "#09090B",
    "Button.DisabledBorder": "#18181B", "Button.Text": "#FAFAFA", "Button.DisabledText": "#52525B",
    "Button.DefaultFace": "#FAFAFA", "Button.DefaultBorder": "#FAFAFA", "Button.DefaultText": "#18181B",
    "Button.DefaultHotFace": "#E4E4E7",
    "Check.Fill": "#09090B", "Check.Border": "#FAFAFA", "Check.Glyph": "#18181B", "Check.HotBorder": "#FAFAFA",
    "Check.HotGlyph": "#18181B", "Check.PressedFill": "#27272A", "Check.PressedBorder": "#FAFAFA",
    "Check.PressedGlyph": "#18181B", "Check.DisabledFill": "#09090B", "Check.DisabledBorder": "#3F3F46",
    "Check.DisabledGlyph": "#09090B", "Check.CheckedFill": "#FAFAFA", "Check.CheckedBorder": "#FAFAFA",
    "Check.CheckedHotFill": "#E4E4E7", "Check.CheckedDisabledFill": "#3F3F46",
    "Radio.CheckedFill": "#09090B", "Radio.CheckedBorder": "#FAFAFA", "Radio.Dot": "#FAFAFA", "Radio.DisabledDot": "#3F3F46",
    "GroupBox.Border": "#27272A", "GroupBox.Text": "#FAFAFA",
    "Edit.ReadOnlyFill": "#18181B", "Edit.Border": "#27272A", "Edit.BorderHot": "#3F3F46",
    "Edit.BorderFocused": "#71717A", "Edit.BorderDisabled": "#18181B",
    "ComboBox.Glyph": "#A1A1AA", "ComboBox.GlyphDisabled": "#3F3F46",
    "ScrollBar.Thumb": "#3F3F46", "ScrollBar.ThumbHot": "#52525B", "ScrollBar.ThumbPressed": "#71717A",
    "ScrollBar.Arrow": "#71717A", "ScrollBar.ArrowDisabled": "#27272A", "ScrollBar.ArrowHotBack": "#27272A",
    "ScrollBar.ArrowPressedBack": "#3F3F46", "ScrollBar.ArrowPressed": "#FAFAFA",
    "Progress.Track": "#27272A", "Progress.Border": "#27272A", "Progress.Fill": "#FAFAFA",
    "TrackBar.Track": "#27272A", "TrackBar.TrackBorder": "#27272A", "TrackBar.Fill": "#FAFAFA",
    "TrackBar.ThumbFill": "#09090B", "TrackBar.ThumbBorder": "#FAFAFA", "TrackBar.ThumbHotFill": "#27272A",
    "TrackBar.ThumbPressedFill": "#3F3F46", "TrackBar.ThumbDisabledFill": "#18181B",
    "TrackBar.ThumbDisabledBorder": "#3F3F46", "TrackBar.Tick": "#3F3F46",
    "TrackBar.Thumb": "#FAFAFA", "TrackBar.ThumbHot": "#FAFAFA", "TrackBar.ThumbPressed": "#FAFAFA", "TrackBar.ThumbDisabled": "#3F3F46",
    "Tab.Face": "#27272A", "Tab.Border": "#27272A", "Tab.HotFace": "#3F3F46", "Tab.HotBorder": "#3F3F46",
    "Tab.SelectedFace": "#09090B", "Tab.Pane": "#09090B", "Tab.Text": "#A1A1AA", "Tab.SelectedText": "#FAFAFA",
    "Header.Separator": "#27272A", "Header.HotFace": "#27272A", "Header.HotBorder": "#27272A",
    "Header.PressedFace": "#3F3F46", "Header.SortArrow": "#A1A1AA", "Header.Text": "#A1A1AA",
    "Item.HotFace": "#18181B", "Item.SelectedFace": "#27272A", "Item.SelectedBorder": "#27272A",
    "Item.SelectedNoFocusFace": "#18181B", "Item.SelectedText": "#FAFAFA",
    "TreeView.Glyph": "#71717A", "TreeView.GlyphOpened": "#FAFAFA", "TreeView.GlyphHot": "#FAFAFA",
    "Status.Gripper": "#3F3F46",
    "ToolTip.Fill": "#FAFAFA", "ToolTip.Border": "#FAFAFA", "ToolTip.Text": "#18181B",
    "ToolTip.CloseHot": "#E4E4E7", "ToolTip.ClosePressed": "#D4D4D8",
    "Menu.Fill": "#09090B", "Menu.Border": "#27272A", "Menu.HotFace": "#27272A", "Menu.HotText": "#FAFAFA",
    "Menu.Separator": "#27272A", "Menu.Glyph": "#FAFAFA",
    "Toolbar.HotFace": "#27272A", "Toolbar.HotBorder": "#27272A", "Toolbar.PressedFace": "#3F3F46", "Toolbar.PressedBorder": "#3F3F46",
    "Window.Border.Active": "#3F3F46", "Window.Border.Inactive": "#27272A", "Window.Caption.Back": "#09090B",
    "Window.Caption.Text": "#FAFAFA", "Window.Caption.TextInactive": "#71717A",
    "Window.Button.GlyphInactive": "#71717A", "Window.Button.GlyphDisabled": "#3F3F46",
    "Window.Button.HotFace": "#27272A", "Window.Button.PressedFace": "#3F3F46",
})
doc("react-dark", "react-light", True,
    {"ColorScheme": "Dark", "DisplayName": "React (dark)", "Description": "WinForms-NT built-in theme: react-light with the dark zinc palette."},
    d, header="""The built-in "react-dark" theme: react-light with the dark zinc palette (only the palette changes).""")

# ------------------------------------------------------------------ bootstrap-light (Bootstrap 5.3)
b = system(control="#F8F9FA", window="#FFFFFF", text="#212529", gray="#6C757D", border="#DEE2E6",
           borderStrong="#CED4DA", borderStronger="#ADB5BD", highlight="#0D6EFD", highlightText="#FFFFFF",
           info="#000000", infoText="#FFFFFF", caption="#F8F9FA", captionText="#212529",
           captionInactiveText="#ADB5BD", desktop="#E9ECEF", workspace="#E9ECEF")
b.update({
    "Accent": "#0D6EFD", "AccentDark": "#0A58CA", "AccentLight": "#CFE2FF", "AccentHover": "#E7F1FF",
    "Muted": "#E9ECEF", "MutedText": "#6C757D", "Ring": "#86B7FE",
    "Button.Face": "#F8F9FA", "Button.Border": "#CED4DA", "Button.HotFace": "#E2E6EA", "Button.HotBorder": "#CED4DA",
    "Button.PressedFace": "#DAE0E5", "Button.PressedBorder": "#ADB5BD", "Button.DisabledFace": "#F8F9FA",
    "Button.DisabledBorder": "#E9ECEF", "Button.Text": "#212529", "Button.DisabledText": "#ADB5BD",
    "Button.DefaultFace": "#0D6EFD", "Button.DefaultBorder": "#0D6EFD", "Button.DefaultText": "#FFFFFF",
    "Button.DefaultHotFace": "#0B5ED7",
    "Check.Fill": "#FFFFFF", "Check.Border": "#ADB5BD", "Check.Glyph": "#FFFFFF", "Check.HotBorder": "#86B7FE",
    "Check.HotGlyph": "#FFFFFF", "Check.PressedFill": "#CFE2FF", "Check.PressedBorder": "#86B7FE",
    "Check.PressedGlyph": "#FFFFFF", "Check.DisabledFill": "#E9ECEF", "Check.DisabledBorder": "#DEE2E6",
    "Check.DisabledGlyph": "#FFFFFF", "Check.CheckedFill": "#0D6EFD", "Check.CheckedBorder": "#0D6EFD",
    "Check.CheckedHotFill": "#0B5ED7", "Check.CheckedDisabledFill": "#9EC5FE",
    "Radio.CheckedFill": "#0D6EFD", "Radio.CheckedBorder": "#0D6EFD", "Radio.Dot": "#FFFFFF", "Radio.DisabledDot": "#FFFFFF",
    "GroupBox.Border": "#DEE2E6", "GroupBox.Text": "#212529",
    "Edit.ReadOnlyFill": "#E9ECEF", "Edit.Border": "#DEE2E6", "Edit.BorderHot": "#CED4DA",
    "Edit.BorderFocused": "#86B7FE", "Edit.BorderDisabled": "#DEE2E6",
    "ComboBox.Glyph": "#343A40", "ComboBox.GlyphDisabled": "#ADB5BD",
    "ScrollBar.Thumb": "#CED4DA", "ScrollBar.ThumbHot": "#ADB5BD", "ScrollBar.ThumbPressed": "#6C757D",
    "ScrollBar.Arrow": "#6C757D", "ScrollBar.ArrowDisabled": "#DEE2E6", "ScrollBar.ArrowHotBack": "#E9ECEF",
    "ScrollBar.ArrowPressedBack": "#DEE2E6", "ScrollBar.ArrowPressed": "#212529",
    "Progress.Track": "#E9ECEF", "Progress.Border": "#E9ECEF", "Progress.Fill": "#0D6EFD",
    "Progress.Error": "#DC3545", "Progress.Paused": "#FFC107",
    "TrackBar.Track": "#DEE2E6", "TrackBar.TrackBorder": "#DEE2E6", "TrackBar.Fill": "#0D6EFD",
    "TrackBar.ThumbFill": "#0D6EFD", "TrackBar.ThumbBorder": "#0D6EFD", "TrackBar.ThumbHotFill": "#3D8BFD",
    "TrackBar.ThumbPressedFill": "#B6D4FE", "TrackBar.ThumbDisabledFill": "#ADB5BD",
    "TrackBar.ThumbDisabledBorder": "#ADB5BD", "TrackBar.Tick": "#CED4DA",
    "TrackBar.Thumb": "#0D6EFD", "TrackBar.ThumbHot": "#3D8BFD", "TrackBar.ThumbPressed": "#B6D4FE", "TrackBar.ThumbDisabled": "#ADB5BD",
    "Tab.Face": "@Control", "Tab.Border": "#DEE2E6", "Tab.HotFace": "#E9ECEF", "Tab.HotBorder": "#E9ECEF",
    "Tab.SelectedFace": "#FFFFFF", "Tab.Pane": "#FFFFFF", "Tab.Text": "#0D6EFD", "Tab.SelectedText": "#495057",
    "Header.Separator": "#DEE2E6", "Header.HotFace": "#F8F9FA", "Header.HotBorder": "#DEE2E6",
    "Header.PressedFace": "#E9ECEF", "Header.SortArrow": "#6C757D", "Header.Text": "#212529",
    "Item.HotFace": "#F8F9FA", "Item.SelectedFace": "#0D6EFD", "Item.SelectedBorder": "#0D6EFD",
    "Item.SelectedNoFocusFace": "#E9ECEF", "Item.SelectedText": "#FFFFFF",
    "TreeView.Glyph": "#6C757D", "TreeView.GlyphOpened": "#212529", "TreeView.GlyphHot": "#0D6EFD",
    "Status.Gripper": "#ADB5BD",
    "ToolTip.Fill": "#000000", "ToolTip.Border": "#000000", "ToolTip.Text": "#FFFFFF",
    "ToolTip.CloseHot": "#343A40", "ToolTip.ClosePressed": "#495057", "ToolTip.InfoIcon": "#0D6EFD",
    "ToolTip.WarningIcon": "#FFC107", "ToolTip.ErrorIcon": "#DC3545",
    "Menu.Fill": "#FFFFFF", "Menu.Border": "#DEE2E6", "Menu.HotFace": "#E9ECEF", "Menu.HotText": "#1E2125",
    "Menu.Separator": "#DEE2E6", "Menu.Glyph": "#212529",
    "Toolbar.HotFace": "#E9ECEF", "Toolbar.HotBorder": "#E9ECEF", "Toolbar.PressedFace": "#DEE2E6", "Toolbar.PressedBorder": "#DEE2E6",
    "Window.Border.Active": "#CED4DA", "Window.Border.Inactive": "#DEE2E6", "Window.Caption.Back": "#F8F9FA",
    "Window.Caption.Text": "#212529", "Window.Caption.TextInactive": "#ADB5BD",
    "Window.Button.GlyphInactive": "#ADB5BD", "Window.Button.GlyphDisabled": "#DEE2E6",
    "Window.Button.HotFace": "#E9ECEF", "Window.Button.PressedFace": "#DEE2E6",
    "Window.CloseButton.HotFace": "#DC3545", "Window.CloseButton.PressedFace": "#B02A37",
})
doc("bootstrap-light", "react-light", False,
    {"ColorScheme": "Light", "DisplayName": "Bootstrap (light)", "Description": "WinForms-NT built-in theme: Bootstrap 5 colors (light)."},
    b, {"BUTTON/3": {"radius": 3}, "TAB/9": {"radius": 0}, "TAB": {"radius": 0}},
    header="""The built-in "bootstrap-light" theme: the Bootstrap 5 light colors (primary #0D6EFD, form controls with
#DEE2E6 borders and the #86B7FE focus color, filled check boxes and radio buttons). It derives from react-light
(shapes, rounded corners); only the palette changes.""")

# ------------------------------------------------------------------ bootstrap-dark (Bootstrap 5.3 dark color mode)
k = system(control="#212529", window="#2B3035", text="#DEE2E6", gray="#6C757D", border="#495057",
           borderStrong="#6C757D", borderStronger="#ADB5BD", highlight="#0D6EFD", highlightText="#FFFFFF",
           info="#FFFFFF", infoText="#000000", caption="#212529", captionText="#DEE2E6",
           captionInactiveText="#6C757D", desktop="#1A1D20", workspace="#1A1D20")
k.update({
    "Accent": "#0D6EFD", "AccentDark": "#6EA8FE", "AccentLight": "#031633", "AccentHover": "#052C65",
    "Muted": "#343A40", "MutedText": "#ADB5BD", "Ring": "#86B7FE",
    "Button.Face": "#343A40", "Button.Border": "#495057", "Button.HotFace": "#3D444B", "Button.HotBorder": "#495057",
    "Button.PressedFace": "#495057", "Button.PressedBorder": "#6C757D", "Button.DisabledFace": "#2B3035",
    "Button.DisabledBorder": "#343A40", "Button.Text": "#DEE2E6", "Button.DisabledText": "#6C757D",
    "Button.DefaultFace": "#0D6EFD", "Button.DefaultBorder": "#0D6EFD", "Button.DefaultText": "#FFFFFF",
    "Button.DefaultHotFace": "#0B5ED7",
    "Check.Fill": "#212529", "Check.Border": "#6C757D", "Check.Glyph": "#FFFFFF", "Check.HotBorder": "#86B7FE",
    "Check.HotGlyph": "#FFFFFF", "Check.PressedFill": "#031633", "Check.PressedBorder": "#86B7FE",
    "Check.PressedGlyph": "#FFFFFF", "Check.DisabledFill": "#343A40", "Check.DisabledBorder": "#495057",
    "Check.DisabledGlyph": "#ADB5BD", "Check.CheckedFill": "#0D6EFD", "Check.CheckedBorder": "#0D6EFD",
    "Check.CheckedHotFill": "#0B5ED7", "Check.CheckedDisabledFill": "#084298",
    "Radio.CheckedFill": "#0D6EFD", "Radio.CheckedBorder": "#0D6EFD", "Radio.Dot": "#FFFFFF", "Radio.DisabledDot": "#ADB5BD",
    "GroupBox.Border": "#495057", "GroupBox.Text": "#DEE2E6",
    "Edit.ReadOnlyFill": "#343A40", "Edit.Border": "#495057", "Edit.BorderHot": "#6C757D",
    "Edit.BorderFocused": "#86B7FE", "Edit.BorderDisabled": "#343A40",
    "ComboBox.Glyph": "#DEE2E6", "ComboBox.GlyphDisabled": "#6C757D",
    "ScrollBar.Thumb": "#495057", "ScrollBar.ThumbHot": "#6C757D", "ScrollBar.ThumbPressed": "#ADB5BD",
    "ScrollBar.Arrow": "#ADB5BD", "ScrollBar.ArrowDisabled": "#495057", "ScrollBar.ArrowHotBack": "#343A40",
    "ScrollBar.ArrowPressedBack": "#495057", "ScrollBar.ArrowPressed": "#FFFFFF",
    "Progress.Track": "#343A40", "Progress.Border": "#343A40", "Progress.Fill": "#0D6EFD",
    "TrackBar.Track": "#495057", "TrackBar.TrackBorder": "#495057", "TrackBar.Fill": "#0D6EFD",
    "TrackBar.ThumbFill": "#0D6EFD", "TrackBar.ThumbBorder": "#0D6EFD", "TrackBar.ThumbHotFill": "#3D8BFD",
    "TrackBar.ThumbPressedFill": "#6EA8FE", "TrackBar.ThumbDisabledFill": "#6C757D",
    "TrackBar.ThumbDisabledBorder": "#6C757D", "TrackBar.Tick": "#6C757D",
    "TrackBar.Thumb": "#0D6EFD", "TrackBar.ThumbHot": "#3D8BFD", "TrackBar.ThumbPressed": "#6EA8FE", "TrackBar.ThumbDisabled": "#6C757D",
    "Tab.Face": "@Control", "Tab.Border": "#495057", "Tab.HotFace": "#343A40", "Tab.HotBorder": "#343A40",
    "Tab.SelectedFace": "#2B3035", "Tab.Pane": "#2B3035", "Tab.Text": "#6EA8FE", "Tab.SelectedText": "#DEE2E6",
    "Header.Separator": "#495057", "Header.HotFace": "#343A40", "Header.HotBorder": "#495057",
    "Header.PressedFace": "#495057", "Header.SortArrow": "#ADB5BD", "Header.Text": "#DEE2E6",
    "Item.HotFace": "#343A40", "Item.SelectedFace": "#0D6EFD", "Item.SelectedBorder": "#0D6EFD",
    "Item.SelectedNoFocusFace": "#495057", "Item.SelectedText": "#FFFFFF",
    "TreeView.Glyph": "#ADB5BD", "TreeView.GlyphOpened": "#DEE2E6", "TreeView.GlyphHot": "#6EA8FE",
    "Status.Gripper": "#6C757D",
    "ToolTip.Fill": "#FFFFFF", "ToolTip.Border": "#FFFFFF", "ToolTip.Text": "#000000",
    "ToolTip.CloseHot": "#E9ECEF", "ToolTip.ClosePressed": "#DEE2E6",
    "Menu.Fill": "#2B3035", "Menu.Border": "#495057", "Menu.HotFace": "#343A40", "Menu.HotText": "#FFFFFF",
    "Menu.Separator": "#495057", "Menu.Glyph": "#DEE2E6",
    "Toolbar.HotFace": "#343A40", "Toolbar.HotBorder": "#343A40", "Toolbar.PressedFace": "#495057", "Toolbar.PressedBorder": "#495057",
    "Window.Border.Active": "#495057", "Window.Border.Inactive": "#343A40", "Window.Caption.Back": "#212529",
    "Window.Caption.Text": "#DEE2E6", "Window.Caption.TextInactive": "#6C757D",
    "Window.Button.GlyphInactive": "#6C757D", "Window.Button.GlyphDisabled": "#495057",
    "Window.Button.HotFace": "#343A40", "Window.Button.PressedFace": "#495057",
    "Window.CloseButton.HotFace": "#DC3545", "Window.CloseButton.PressedFace": "#B02A37",
})
doc("bootstrap-dark", "bootstrap-light", True,
    {"ColorScheme": "Dark", "DisplayName": "Bootstrap (dark)", "Description": "WinForms-NT built-in theme: Bootstrap 5 colors (dark color mode)."},
    k, header="""The built-in "bootstrap-dark" theme: bootstrap-light with the Bootstrap 5.3 dark color mode palette.""")

# Sanity: every palette defines the same keys.
for name, pal in [("react-dark", d), ("bootstrap-light", b), ("bootstrap-dark", k)]:
    missing = set(p) - set(pal)
    print(name, "inherits", sorted(missing))

# ================================================================== macOS (Sonoma/Sequoia look)
def mac_thumb(fill, border):
    return {"shape": "none", "glyph": None, "layers": [
        {"shape": "ellipse", "size": [13, 13], "fixedSize": True, "fill": fill, "border": border, "borderWidth": 1}]}

mac_parts = {
    # Push buttons: rounded 5 px; the default button is the accent gradient.
    "BUTTON/1": {"radius": 5},
    "BUTTON/1/5, BUTTON/1/6": {"fill": {"gradient": ["@Button.DefaultFace", "@Button.DefaultFaceEnd"], "angle": 90}},
    "BUTTON/3": {"radius": 3},
    "BUTTON/4": {"radius": 5},
    # Text fields and combo boxes: 3 px corners; drop-down button: the accent chevron box of pop-up buttons.
    "EDIT/1, EDIT/3, EDIT/4, EDIT/5, EDIT/6": {"radius": 3},
    "COMBOBOX/4": {"radius": 3},
    "COMBOBOX/5": {"radius": 5},
    "COMBOBOX/1, COMBOBOX/6, COMBOBOX/7": {"fill": "@ComboBox.ButtonFill", "border": None, "radius": 4, "inset": [2, 3, 2, 3], "glyphColor": "@ComboBox.ButtonGlyph", "glyphSize": 7, "glyphThickness": 1.5},
    "COMBOBOX/1/2, COMBOBOX/6/2, COMBOBOX/7/2": {"fill": "@ComboBox.ButtonFill"},
    "COMBOBOX/1/3, COMBOBOX/6/3, COMBOBOX/7/3": {"fill": "@ComboBox.ButtonPressedFill"},
    "COMBOBOX/1/4, COMBOBOX/6/4, COMBOBOX/7/4": {"fill": "@ComboBox.ButtonDisabledFill", "glyphColor": "@ComboBox.ButtonGlyph"},
    # Scroll bars: no arrows, a thin pill thumb (overlay scroller look).
    ", ".join(f"SCROLLBAR/1/{s}" for s in range(1, 21)): {"glyph": None, "fill": "@ScrollBar.Track", "border": None, "radius": 0, "inset": [0, 0, 0, 0]},
    "SCROLLBAR/2": {"inset": [2, 5, 2, 5], "radius": 4},
    "SCROLLBAR/3": {"inset": [5, 2, 5, 2], "radius": 4},
    "SCROLLBAR/2/2, SCROLLBAR/2/3": {"inset": [2, 4, 2, 4]},
    "SCROLLBAR/3/2, SCROLLBAR/3/3": {"inset": [4, 2, 4, 2]},
    # Steppers: a rounded white box.
    "SPIN, PAGE": {"fill": "@Button.Face", "border": "@Button.Border", "radius": 3},
    "SPIN/0/2, PAGE/0/2": {"fill": "@Button.Face", "border": "@Button.Border"},
    "SPIN/0/3, PAGE/0/3": {"fill": "@Button.PressedFace", "border": "@Button.Border"},
    "SPIN/0/4, PAGE/0/4": {"fill": "@Button.DisabledFace", "border": "@Button.DisabledBorder"},
    "PROGRESS": {"radius": 3},
    "PROGRESS/3, PROGRESS/4, PROGRESS/5, PROGRESS/6": {"radius": 3},
    ", ".join(f"TRACKBAR/{t}" for t in trackbar_thumbs): mac_thumb("@TrackBar.ThumbFill", "@TrackBar.ThumbBorder"),
    ", ".join(f"TRACKBAR/{t}/2" for t in trackbar_thumbs): mac_thumb("@TrackBar.ThumbHotFill", "@TrackBar.ThumbBorder"),
    ", ".join(f"TRACKBAR/{t}/3" for t in trackbar_thumbs): mac_thumb("@TrackBar.ThumbPressedFill", "@TrackBar.ThumbBorder"),
    ", ".join(f"TRACKBAR/{t}/5" for t in trackbar_thumbs): mac_thumb("@TrackBar.ThumbDisabledFill", "@TrackBar.ThumbDisabledBorder"),
    "TAB/9": {"radius": 6},
    "TOOLTIP": {"radius": 4},
    "MENU/14": {"radius": 4, "inset": [5, 0, 5, 0]},
}

mac_metrics = {"Window.Mac": 1, "Window.CornerRadius": 10, "ToolTip.Radius": 4, "Balloon.Radius": 8}

ml = system(control="#ECECEC", window="#FFFFFF", text="#1D1D1F", gray="#A5A5A5", border="#D1D1D1",
            borderStrong="#BFBFBF", borderStronger="#8E8E93", highlight="#0064E1", highlightText="#FFFFFF",
            info="#F6F6F6", infoText="#1D1D1F", caption="#E8E8E8", captionText="#1D1D1F",
            captionInactiveText="#B5B5B5", desktop="#3A6EA5", workspace="#DCDCDC")
ml.update({
    "Accent": "#007AFF", "AccentDark": "#0064E1", "AccentLight": "#CCE4FF", "AccentHover": "#E5F1FF",
    "Muted": "#E3E3E3", "MutedText": "#6E6E73", "Ring": "#7FB5FF",
    "Button.Face": "#FFFFFF", "Button.Border": "#C4C4C4", "Button.HotFace": "#FFFFFF", "Button.HotBorder": "#C4C4C4",
    "Button.PressedFace": "#E1E1E1", "Button.PressedBorder": "#B5B5B5", "Button.DisabledFace": "#F6F6F6",
    "Button.DisabledBorder": "#DCDCDC", "Button.Text": "#1D1D1F", "Button.DisabledText": "#B5B5B5",
    "Button.DefaultFace": "#3B99FC", "Button.DefaultFaceEnd": "#0A6CFF", "Button.DefaultBorder": "#0A63E0",
    "Button.DefaultText": "#FFFFFF", "Button.DefaultHotFace": "#0A6CFF",
    "Check.Fill": "#FFFFFF", "Check.Border": "#B4B4B4", "Check.Glyph": "#FFFFFF", "Check.HotBorder": "#B4B4B4",
    "Check.HotGlyph": "#FFFFFF", "Check.PressedFill": "#E1E1E1", "Check.PressedBorder": "#A0A0A0",
    "Check.PressedGlyph": "#FFFFFF", "Check.DisabledFill": "#F6F6F6", "Check.DisabledBorder": "#DCDCDC",
    "Check.DisabledGlyph": "#FFFFFF", "Check.CheckedFill": "#007AFF", "Check.CheckedBorder": "#0A63E0",
    "Check.CheckedHotFill": "#007AFF", "Check.CheckedDisabledFill": "#B3D7FF",
    "Radio.CheckedFill": "#007AFF", "Radio.CheckedBorder": "#0A63E0", "Radio.Dot": "#FFFFFF", "Radio.DisabledDot": "#FFFFFF",
    "GroupBox.Border": "#D1D1D1", "GroupBox.Text": "#1D1D1F",
    "Edit.ReadOnlyFill": "#F6F6F6", "Edit.Border": "#C8C8C8", "Edit.BorderHot": "#C8C8C8",
    "Edit.BorderFocused": "#7FB5FF", "Edit.BorderDisabled": "#DCDCDC",
    "ComboBox.Glyph": "#6E6E73", "ComboBox.GlyphDisabled": "#C8C8C8",
    "ComboBox.ButtonFill": "#007AFF", "ComboBox.ButtonPressedFill": "#0058D0", "ComboBox.ButtonDisabledFill": "#C8C8C8",
    "ComboBox.ButtonGlyph": "#FFFFFF",
    "ScrollBar.Track": "#FAFAFA", "ScrollBar.Thumb": "#C1C1C1", "ScrollBar.ThumbHot": "#7D7D7D",
    "ScrollBar.ThumbPressed": "#6E6E6E", "ScrollBar.Arrow": "#7D7D7D", "ScrollBar.ArrowDisabled": "#D1D1D1",
    "ScrollBar.ArrowHotBack": "#FAFAFA", "ScrollBar.ArrowPressedBack": "#FAFAFA", "ScrollBar.ArrowPressed": "#1D1D1F",
    "Progress.Track": "#E3E3E3", "Progress.Border": "#E3E3E3", "Progress.Fill": "#007AFF",
    "Progress.Error": "#FF3B30", "Progress.Paused": "#FFCC00",
    "TrackBar.Track": "#D5D5D5", "TrackBar.TrackBorder": "#D5D5D5", "TrackBar.Fill": "#007AFF",
    "TrackBar.ThumbFill": "#FFFFFF", "TrackBar.ThumbBorder": "#B4B4B4", "TrackBar.ThumbHotFill": "#FFFFFF",
    "TrackBar.ThumbPressedFill": "#F0F0F0", "TrackBar.ThumbDisabledFill": "#F6F6F6",
    "TrackBar.ThumbDisabledBorder": "#DCDCDC", "TrackBar.Tick": "#B4B4B4",
    "TrackBar.Thumb": "#FFFFFF", "TrackBar.ThumbHot": "#FFFFFF", "TrackBar.ThumbPressed": "#F0F0F0", "TrackBar.ThumbDisabled": "#F6F6F6",
    "Tab.Face": "#E3E3E3", "Tab.Border": "#D1D1D1", "Tab.HotFace": "#E3E3E3", "Tab.HotBorder": "#D1D1D1",
    "Tab.SelectedFace": "#FFFFFF", "Tab.Pane": "#E6E6E6", "Tab.Text": "#1D1D1F", "Tab.SelectedText": "#1D1D1F",
    "Header.Separator": "#E0E0E0", "Header.HotFace": "#FFFFFF", "Header.HotBorder": "#E0E0E0",
    "Header.PressedFace": "#F0F0F0", "Header.SortArrow": "#8E8E93", "Header.Text": "#6E6E73",
    "Item.HotFace": "#00000000", "Item.SelectedFace": "#0064E1", "Item.SelectedBorder": "#0064E1",
    "Item.SelectedNoFocusFace": "#DCDCDC", "Item.SelectedText": "#FFFFFF",
    "TreeView.Glyph": "#8E8E93", "TreeView.GlyphOpened": "#8E8E93", "TreeView.GlyphHot": "#1D1D1F",
    "Status.Gripper": "#BFBFBF",
    "ToolTip.Fill": "#F6F6F6", "ToolTip.Border": "#CDCDCD", "ToolTip.Text": "#1D1D1F",
    "ToolTip.CloseHot": "#E3E3E3", "ToolTip.ClosePressed": "#D1D1D1", "ToolTip.InfoIcon": "#007AFF",
    "ToolTip.WarningIcon": "#FFCC00", "ToolTip.ErrorIcon": "#FF3B30",
    "Menu.Fill": "#F2F2F2", "Menu.Border": "#C8C8C8", "Menu.HotFace": "#007AFF", "Menu.HotText": "#FFFFFF",
    "Menu.Separator": "#D6D6D6", "Menu.Glyph": "#1D1D1F",
    "Toolbar.HotFace": "#E0E0E0", "Toolbar.HotBorder": "#E0E0E0", "Toolbar.PressedFace": "#D1D1D1", "Toolbar.PressedBorder": "#D1D1D1",
    "Window.Border.Active": "#B4B4B4", "Window.Border.Inactive": "#C8C8C8", "Window.Caption.Back": "#E8E8E8",
    "Window.Caption.BackInactive": "#F6F6F6",
    "Window.Caption.Text": "#1D1D1F", "Window.Caption.TextInactive": "#B5B5B5",
    "Window.Button.GlyphInactive": "#B5B5B5", "Window.Button.GlyphDisabled": "#D1D1D1",
    "Window.Button.HotFace": "#E0E0E0", "Window.Button.PressedFace": "#D1D1D1",
    "Window.CloseButton.HotFace": "#FF5F57", "Window.CloseButton.PressedFace": "#E2463F",
    "Window.Mac.Close": "#FF5F57", "Window.Mac.CloseBorder": "#E2463F",
    "Window.Mac.Minimize": "#FEBC2E", "Window.Mac.MinimizeBorder": "#E1A116",
    "Window.Mac.Zoom": "#28C840", "Window.Mac.ZoomBorder": "#12AC28",
    "Window.Mac.Inactive": "#DCDCDC", "Window.Mac.InactiveBorder": "#C9C9C9",
    "Window.Mac.Glyph": "#000000/55%",
})
doc("macos-light", "react-light", False,
    {"ColorScheme": "Light", "DisplayName": "macOS (light)", "Description": "WinForms-NT built-in theme: the macOS Aqua look (light)."},
    ml, mac_parts, mac_metrics,
    header="""The built-in "macos-light" theme: the macOS (Sonoma/Sequoia) Aqua look. Traffic light buttons on the left, a
centered title and rounded window corners (metrics Window.Mac and Window.CornerRadius), the blue accent on check
boxes, radio buttons, default buttons and pop-up chevrons, overlay-style scroll bars without arrows. Same metrics
as windows11-light, so layouts do not change. Shapes derive from react-light.""", animations=mac_animations)

md = system(control="#2A2A2A", window="#1E1E1E", text="#DFDFDF", gray="#6E6E6E", border="#3D3D3D",
            borderStrong="#4A4A4A", borderStronger="#6E6E6E", highlight="#0058D0", highlightText="#FFFFFF",
            info="#3C3C3C", infoText="#DFDFDF", caption="#363636", captionText="#DFDFDF",
            captionInactiveText="#6E6E6E", desktop="#1A1A1A", workspace="#1A1A1A")
md.update({
    "Accent": "#0A84FF", "AccentDark": "#409CFF", "AccentLight": "#0A3D73", "AccentHover": "#14304F",
    "Muted": "#3A3A3A", "MutedText": "#9A9A9A", "Ring": "#2F6FC9",
    "Button.Face": "#5C5C5E", "Button.Border": "#5C5C5E", "Button.HotFace": "#5C5C5E", "Button.HotBorder": "#5C5C5E",
    "Button.PressedFace": "#7A7A7C", "Button.PressedBorder": "#7A7A7C", "Button.DisabledFace": "#3A3A3A",
    "Button.DisabledBorder": "#3A3A3A", "Button.Text": "#E6E6E6", "Button.DisabledText": "#6E6E6E",
    "Button.DefaultFace": "#2C8FFF", "Button.DefaultFaceEnd": "#0B66E4", "Button.DefaultBorder": "#0B66E4",
    "Button.DefaultText": "#FFFFFF", "Button.DefaultHotFace": "#0B66E4",
    "Check.Fill": "#3C3C3C", "Check.Border": "#5A5A5A", "Check.Glyph": "#FFFFFF", "Check.HotBorder": "#5A5A5A",
    "Check.HotGlyph": "#FFFFFF", "Check.PressedFill": "#5A5A5A", "Check.PressedBorder": "#6E6E6E",
    "Check.PressedGlyph": "#FFFFFF", "Check.DisabledFill": "#2F2F2F", "Check.DisabledBorder": "#3D3D3D",
    "Check.DisabledGlyph": "#6E6E6E", "Check.CheckedFill": "#0A84FF", "Check.CheckedBorder": "#0A84FF",
    "Check.CheckedHotFill": "#0A84FF", "Check.CheckedDisabledFill": "#0A3D73",
    "Radio.CheckedFill": "#0A84FF", "Radio.CheckedBorder": "#0A84FF", "Radio.Dot": "#FFFFFF", "Radio.DisabledDot": "#6E6E6E",
    "GroupBox.Border": "#3D3D3D", "GroupBox.Text": "#DFDFDF",
    "Edit.ReadOnlyFill": "#2A2A2A", "Edit.Border": "#4A4A4A", "Edit.BorderHot": "#4A4A4A",
    "Edit.BorderFocused": "#2F6FC9", "Edit.BorderDisabled": "#3A3A3A",
    "ComboBox.Glyph": "#9A9A9A", "ComboBox.GlyphDisabled": "#4A4A4A",
    "ComboBox.ButtonFill": "#0A84FF", "ComboBox.ButtonPressedFill": "#0060D0", "ComboBox.ButtonDisabledFill": "#4A4A4A",
    "ComboBox.ButtonGlyph": "#FFFFFF",
    "ScrollBar.Track": "#2A2A2A", "ScrollBar.Thumb": "#5E5E5E", "ScrollBar.ThumbHot": "#8E8E8E",
    "ScrollBar.ThumbPressed": "#A0A0A0", "ScrollBar.Arrow": "#8E8E8E", "ScrollBar.ArrowDisabled": "#4A4A4A",
    "ScrollBar.ArrowHotBack": "#2A2A2A", "ScrollBar.ArrowPressedBack": "#2A2A2A", "ScrollBar.ArrowPressed": "#FFFFFF",
    "Progress.Track": "#3A3A3A", "Progress.Border": "#3A3A3A", "Progress.Fill": "#0A84FF",
    "TrackBar.Track": "#4A4A4A", "TrackBar.TrackBorder": "#4A4A4A", "TrackBar.Fill": "#0A84FF",
    "TrackBar.ThumbFill": "#CFCFCF", "TrackBar.ThumbBorder": "#CFCFCF", "TrackBar.ThumbHotFill": "#DADADA",
    "TrackBar.ThumbPressedFill": "#E6E6E6", "TrackBar.ThumbDisabledFill": "#4A4A4A",
    "TrackBar.ThumbDisabledBorder": "#4A4A4A", "TrackBar.Tick": "#5A5A5A",
    "TrackBar.Thumb": "#CFCFCF", "TrackBar.ThumbHot": "#DADADA", "TrackBar.ThumbPressed": "#E6E6E6", "TrackBar.ThumbDisabled": "#4A4A4A",
    "Tab.Face": "#3A3A3A", "Tab.Border": "#3D3D3D", "Tab.HotFace": "#3A3A3A", "Tab.HotBorder": "#3D3D3D",
    "Tab.SelectedFace": "#636366", "Tab.Pane": "#262626", "Tab.Text": "#DFDFDF", "Tab.SelectedText": "#FFFFFF",
    "Header.Separator": "#3A3A3A", "Header.HotFace": "#1E1E1E", "Header.HotBorder": "#3A3A3A",
    "Header.PressedFace": "#2A2A2A", "Header.SortArrow": "#9A9A9A", "Header.Text": "#9A9A9A",
    "Item.HotFace": "#00000000", "Item.SelectedFace": "#0058D0", "Item.SelectedBorder": "#0058D0",
    "Item.SelectedNoFocusFace": "#464646", "Item.SelectedText": "#FFFFFF",
    "TreeView.Glyph": "#8E8E93", "TreeView.GlyphOpened": "#8E8E93", "TreeView.GlyphHot": "#DFDFDF",
    "Status.Gripper": "#5A5A5A",
    "ToolTip.Fill": "#3C3C3C", "ToolTip.Border": "#545454", "ToolTip.Text": "#DFDFDF",
    "ToolTip.CloseHot": "#545454", "ToolTip.ClosePressed": "#6E6E6E",
    "Menu.Fill": "#2D2D2D", "Menu.Border": "#474747", "Menu.HotFace": "#0A84FF", "Menu.HotText": "#FFFFFF",
    "Menu.Separator": "#474747", "Menu.Glyph": "#DFDFDF",
    "Toolbar.HotFace": "#3A3A3A", "Toolbar.HotBorder": "#3A3A3A", "Toolbar.PressedFace": "#4A4A4A", "Toolbar.PressedBorder": "#4A4A4A",
    "Window.Border.Active": "#555555", "Window.Border.Inactive": "#464646", "Window.Caption.Back": "#363636",
    "Window.Caption.BackInactive": "#2A2A2A",
    "Window.Caption.Text": "#DFDFDF", "Window.Caption.TextInactive": "#6E6E6E",
    "Window.Button.GlyphInactive": "#6E6E6E", "Window.Button.GlyphDisabled": "#4A4A4A",
    "Window.Button.HotFace": "#3A3A3A", "Window.Button.PressedFace": "#4A4A4A",
    "Window.Mac.Inactive": "#4D4D4D", "Window.Mac.InactiveBorder": "#3D3D3D",
})
doc("macos-dark", "macos-light", True,
    {"ColorScheme": "Dark", "DisplayName": "macOS (dark)", "Description": "WinForms-NT built-in theme: the macOS Aqua look (dark)."},
    md, header="""The built-in "macos-dark" theme: macos-light with the macOS dark appearance palette.""")

for name, pal in [("macos-light", ml), ("macos-dark", md)]:
    print(name, "missing vs react-light", sorted(set(p) - set(pal)))

# ================================================================== GNOME Adwaita (libadwaita, GNOME 46/47)
gnome_parts = {
    "BUTTON/1": {"radius": 6},
    "BUTTON/3": {"radius": 4},
    "BUTTON/4": {"radius": 6},
    "EDIT/1, EDIT/3, EDIT/4, EDIT/5, EDIT/6": {"radius": 4},
    "COMBOBOX/4": {"radius": 4},
    "COMBOBOX/5": {"radius": 6},
    # Overlay scroll bars: no arrows, a pill slider.
    ", ".join(f"SCROLLBAR/1/{s}" for s in range(1, 21)): {"glyph": None, "fill": "@ScrollBar.Track", "border": None, "radius": 0, "inset": [0, 0, 0, 0]},
    "SCROLLBAR/2": {"inset": [2, 5, 2, 5], "radius": 4},
    "SCROLLBAR/3": {"inset": [5, 2, 5, 2], "radius": 4},
    "SCROLLBAR/2/2, SCROLLBAR/2/3": {"inset": [2, 4, 2, 4]},
    "SCROLLBAR/3/2, SCROLLBAR/3/3": {"inset": [4, 2, 4, 2]},
    "SPIN, PAGE": {"fill": "@Button.Face", "border": None, "radius": 4},
    "PROGRESS": {"radius": 3},
    "PROGRESS/3, PROGRESS/4, PROGRESS/5, PROGRESS/6": {"radius": 3},
    ", ".join(f"TRACKBAR/{t}" for t in trackbar_thumbs): mac_thumb("@TrackBar.ThumbFill", "@TrackBar.ThumbBorder"),
    ", ".join(f"TRACKBAR/{t}/2" for t in trackbar_thumbs): mac_thumb("@TrackBar.ThumbHotFill", "@TrackBar.ThumbBorder"),
    ", ".join(f"TRACKBAR/{t}/3" for t in trackbar_thumbs): mac_thumb("@TrackBar.ThumbPressedFill", "@TrackBar.ThumbBorder"),
    ", ".join(f"TRACKBAR/{t}/5" for t in trackbar_thumbs): mac_thumb("@TrackBar.ThumbDisabledFill", "@TrackBar.ThumbDisabledBorder"),
    "TAB": {"radius": 6, "borderSides": "left,top,right,bottom", "border": None},
    "TAB/9": {"radius": 8},
    "TOOLTIP": {"radius": 6},
    "MENU/14": {"radius": 6, "inset": [6, 0, 6, 0]},
}
gnome_metrics = {"Window.Gnome": 1, "Window.CornerRadius": 12, "ToolTip.Radius": 6, "Balloon.Radius": 12}

gl = system(control="#FAFAFA", window="#FFFFFF", text="#303034", gray="#929295", border="#DCDCDD",
            borderStrong="#C5C5C7", borderStronger="#929295", highlight="#3584E4", highlightText="#FFFFFF",
            info="#2E2E33", infoText="#FFFFFF", caption="#EBEBED", captionText="#303034",
            captionInactiveText="#9A9A9D", desktop="#3584E4", workspace="#EBEBED")
gl.update({
    "Accent": "#3584E4", "AccentDark": "#1C71D8", "AccentLight": "#CDE0F8", "AccentHover": "#E8F0FC",
    "Muted": "#E6E6E7", "MutedText": "#77777B", "Ring": "#9AC1F1",
    "Button.Face": "#E6E6E7", "Button.Border": "#E6E6E7", "Button.HotFace": "#DCDCDE", "Button.HotBorder": "#DCDCDE",
    "Button.PressedFace": "#CDCDD0", "Button.PressedBorder": "#CDCDD0", "Button.DisabledFace": "#F0F0F0",
    "Button.DisabledBorder": "#F0F0F0", "Button.Text": "#303034", "Button.DisabledText": "#A8A8AA",
    "Button.DefaultFace": "#3584E4", "Button.DefaultBorder": "#3584E4", "Button.DefaultText": "#FFFFFF",
    "Button.DefaultHotFace": "#4A90E7",
    "Check.Fill": "#FFFFFF", "Check.Border": "#B9B9BB", "Check.Glyph": "#FFFFFF", "Check.HotBorder": "#9C9C9F",
    "Check.HotGlyph": "#FFFFFF", "Check.PressedFill": "#E6E6E7", "Check.PressedBorder": "#9C9C9F",
    "Check.PressedGlyph": "#FFFFFF", "Check.DisabledFill": "#F6F6F6", "Check.DisabledBorder": "#DCDCDD",
    "Check.DisabledGlyph": "#FFFFFF", "Check.CheckedFill": "#3584E4", "Check.CheckedBorder": "#3584E4",
    "Check.CheckedHotFill": "#4A90E7", "Check.CheckedDisabledFill": "#A9C9F3",
    "Radio.CheckedFill": "#3584E4", "Radio.CheckedBorder": "#3584E4", "Radio.Dot": "#FFFFFF", "Radio.DisabledDot": "#FFFFFF",
    "GroupBox.Border": "#DCDCDD", "GroupBox.Text": "#303034",
    "Edit.ReadOnlyFill": "#F4F4F5", "Edit.Border": "#D3D3D5", "Edit.BorderHot": "#BDBDC0",
    "Edit.BorderFocused": "#3584E4", "Edit.BorderDisabled": "#E6E6E7",
    "ComboBox.Glyph": "#303034", "ComboBox.GlyphDisabled": "#B9B9BB",
    "ScrollBar.Track": "#FAFAFA", "ScrollBar.Thumb": "#C2C2C4", "ScrollBar.ThumbHot": "#929295",
    "ScrollBar.ThumbPressed": "#7A7A7D", "ScrollBar.Arrow": "#929295", "ScrollBar.ArrowDisabled": "#DCDCDD",
    "ScrollBar.ArrowHotBack": "#FAFAFA", "ScrollBar.ArrowPressedBack": "#FAFAFA", "ScrollBar.ArrowPressed": "#303034",
    "Progress.Track": "#DDDDDF", "Progress.Border": "#DDDDDF", "Progress.Fill": "#3584E4",
    "Progress.Error": "#E01B24", "Progress.Paused": "#E5A50A",
    "TrackBar.Track": "#DDDDDF", "TrackBar.TrackBorder": "#DDDDDF", "TrackBar.Fill": "#3584E4",
    "TrackBar.ThumbFill": "#FFFFFF", "TrackBar.ThumbBorder": "#B9B9BB", "TrackBar.ThumbHotFill": "#FFFFFF",
    "TrackBar.ThumbPressedFill": "#F0F0F0", "TrackBar.ThumbDisabledFill": "#F6F6F6",
    "TrackBar.ThumbDisabledBorder": "#DCDCDD", "TrackBar.Tick": "#C5C5C7",
    "TrackBar.Thumb": "#FFFFFF", "TrackBar.ThumbHot": "#FFFFFF", "TrackBar.ThumbPressed": "#F0F0F0", "TrackBar.ThumbDisabled": "#F6F6F6",
    "Tab.Face": "#FAFAFA", "Tab.Border": "#DCDCDD", "Tab.HotFace": "#EDEDEE", "Tab.HotBorder": "#EDEDEE",
    "Tab.SelectedFace": "#E6E6E7", "Tab.Pane": "#FFFFFF", "Tab.Text": "#303034", "Tab.SelectedText": "#303034",
    "Header.Separator": "#E4E4E6", "Header.HotFace": "#F4F4F5", "Header.HotBorder": "#E4E4E6",
    "Header.PressedFace": "#E6E6E7", "Header.SortArrow": "#929295", "Header.Text": "#5E5E62",
    "Item.HotFace": "#F0F0F1", "Item.SelectedFace": "#D3E3F9", "Item.SelectedBorder": "#D3E3F9",
    "Item.SelectedNoFocusFace": "#E6E6E7", "Item.SelectedText": "#303034",
    "TreeView.Glyph": "#929295", "TreeView.GlyphOpened": "#303034", "TreeView.GlyphHot": "#303034",
    "Status.Gripper": "#C5C5C7",
    "ToolTip.Fill": "#2E2E33", "ToolTip.Border": "#2E2E33", "ToolTip.Text": "#FFFFFF",
    "ToolTip.CloseHot": "#45454A", "ToolTip.ClosePressed": "#55555A", "ToolTip.InfoIcon": "#3584E4",
    "ToolTip.WarningIcon": "#E5A50A", "ToolTip.ErrorIcon": "#E01B24",
    "Menu.Fill": "#FFFFFF", "Menu.Border": "#D3D3D5", "Menu.HotFace": "#EDEDEE", "Menu.HotText": "#303034",
    "Menu.Separator": "#E4E4E6", "Menu.Glyph": "#303034",
    "Toolbar.HotFace": "#E6E6E7", "Toolbar.HotBorder": "#E6E6E7", "Toolbar.PressedFace": "#DCDCDE", "Toolbar.PressedBorder": "#DCDCDE",
    "Window.Border.Active": "#BDBDBF", "Window.Border.Inactive": "#D3D3D5", "Window.Caption.Back": "#EBEBED",
    "Window.Caption.BackInactive": "#FAFAFA",
    "Window.Caption.Text": "#303034", "Window.Caption.TextInactive": "#9A9A9D",
    "Window.Button.GlyphInactive": "#9A9A9D", "Window.Button.GlyphDisabled": "#C5C5C7",
    "Window.Button.HotFace": "#DCDCDE", "Window.Button.PressedFace": "#CDCDD0",
    "Window.CloseButton.HotFace": "#DCDCDE", "Window.CloseButton.PressedFace": "#CDCDD0", "Window.CloseButton.HotGlyph": "#303034",
    "Window.Gnome.ButtonFace": "#DFDFE1", "Window.Gnome.ButtonHot": "#D3D3D6", "Window.Gnome.ButtonPressed": "#C3C3C6",
    "Window.Gnome.ButtonFaceInactive": "#EFEFF0",
})
doc("gnome-light", "react-light", False,
    {"ColorScheme": "Light", "DisplayName": "GNOME Adwaita (light)", "Description": "WinForms-NT built-in theme: the GNOME libadwaita look (light)."},
    gl, gnome_parts, gnome_metrics,
    header="""The built-in "gnome-light" theme: the GNOME (libadwaita, GNOME 46/47) Adwaita look. Header bar with a centered
bold title and round gray buttons on the right, rounded window corners (metrics Window.Gnome and
Window.CornerRadius), filled flat buttons, the #3584E4 accent, overlay-style scroll bars. Same metrics as
windows11-light, so layouts do not change. Shapes derive from react-light.""", animations=gnome_animations)

gd = system(control="#242424", window="#1E1E1E", text="#FFFFFF", gray="#919191", border="#454545",
            borderStrong="#555555", borderStronger="#7A7A7A", highlight="#3584E4", highlightText="#FFFFFF",
            info="#141414", infoText="#FFFFFF", caption="#303030", captionText="#FFFFFF",
            captionInactiveText="#8A8A8A", desktop="#1A1A1A", workspace="#1A1A1A")
gd.update({
    "Accent": "#3584E4", "AccentDark": "#78AEED", "AccentLight": "#2A4466", "AccentHover": "#253447",
    "Muted": "#3A3A3A", "MutedText": "#A0A0A0", "Ring": "#4A7FC1",
    "Button.Face": "#3A3A3A", "Button.Border": "#3A3A3A", "Button.HotFace": "#444444", "Button.HotBorder": "#444444",
    "Button.PressedFace": "#555555", "Button.PressedBorder": "#555555", "Button.DisabledFace": "#2E2E2E",
    "Button.DisabledBorder": "#2E2E2E", "Button.Text": "#FFFFFF", "Button.DisabledText": "#6E6E6E",
    "Button.DefaultFace": "#3584E4", "Button.DefaultBorder": "#3584E4", "Button.DefaultText": "#FFFFFF",
    "Button.DefaultHotFace": "#4A90E7",
    "Check.Fill": "#2C2C2C", "Check.Border": "#6A6A6A", "Check.Glyph": "#FFFFFF", "Check.HotBorder": "#8A8A8A",
    "Check.HotGlyph": "#FFFFFF", "Check.PressedFill": "#3A3A3A", "Check.PressedBorder": "#8A8A8A",
    "Check.PressedGlyph": "#FFFFFF", "Check.DisabledFill": "#282828", "Check.DisabledBorder": "#3E3E3E",
    "Check.DisabledGlyph": "#6E6E6E", "Check.CheckedFill": "#3584E4", "Check.CheckedBorder": "#3584E4",
    "Check.CheckedHotFill": "#4A90E7", "Check.CheckedDisabledFill": "#2A4466",
    "Radio.CheckedFill": "#3584E4", "Radio.CheckedBorder": "#3584E4", "Radio.Dot": "#FFFFFF", "Radio.DisabledDot": "#6E6E6E",
    "GroupBox.Border": "#454545", "GroupBox.Text": "#FFFFFF",
    "Edit.ReadOnlyFill": "#2A2A2A", "Edit.Border": "#454545", "Edit.BorderHot": "#5A5A5A",
    "Edit.BorderFocused": "#78AEED", "Edit.BorderDisabled": "#303030",
    "ComboBox.Glyph": "#FFFFFF", "ComboBox.GlyphDisabled": "#6E6E6E",
    "ScrollBar.Track": "#242424", "ScrollBar.Thumb": "#5A5A5A", "ScrollBar.ThumbHot": "#8A8A8A",
    "ScrollBar.ThumbPressed": "#A0A0A0", "ScrollBar.Arrow": "#8A8A8A", "ScrollBar.ArrowDisabled": "#3A3A3A",
    "ScrollBar.ArrowHotBack": "#242424", "ScrollBar.ArrowPressedBack": "#242424", "ScrollBar.ArrowPressed": "#FFFFFF",
    "Progress.Track": "#3A3A3A", "Progress.Border": "#3A3A3A", "Progress.Fill": "#3584E4",
    "TrackBar.Track": "#454545", "TrackBar.TrackBorder": "#454545", "TrackBar.Fill": "#3584E4",
    "TrackBar.ThumbFill": "#F0F0F0", "TrackBar.ThumbBorder": "#F0F0F0", "TrackBar.ThumbHotFill": "#FFFFFF",
    "TrackBar.ThumbPressedFill": "#DADADA", "TrackBar.ThumbDisabledFill": "#555555",
    "TrackBar.ThumbDisabledBorder": "#555555", "TrackBar.Tick": "#5A5A5A",
    "TrackBar.Thumb": "#F0F0F0", "TrackBar.ThumbHot": "#FFFFFF", "TrackBar.ThumbPressed": "#DADADA", "TrackBar.ThumbDisabled": "#555555",
    "Tab.Face": "#242424", "Tab.Border": "#454545", "Tab.HotFace": "#2E2E2E", "Tab.HotBorder": "#2E2E2E",
    "Tab.SelectedFace": "#3A3A3A", "Tab.Pane": "#1E1E1E", "Tab.Text": "#FFFFFF", "Tab.SelectedText": "#FFFFFF",
    "Header.Separator": "#3A3A3A", "Header.HotFace": "#2A2A2A", "Header.HotBorder": "#3A3A3A",
    "Header.PressedFace": "#333333", "Header.SortArrow": "#919191", "Header.Text": "#D0D0D0",
    "Item.HotFace": "#2A2A2A", "Item.SelectedFace": "#2A4466", "Item.SelectedBorder": "#2A4466",
    "Item.SelectedNoFocusFace": "#3A3A3A", "Item.SelectedText": "#FFFFFF",
    "TreeView.Glyph": "#919191", "TreeView.GlyphOpened": "#FFFFFF", "TreeView.GlyphHot": "#FFFFFF",
    "Status.Gripper": "#5A5A5A",
    "ToolTip.Fill": "#141414", "ToolTip.Border": "#3A3A3A", "ToolTip.Text": "#FFFFFF",
    "ToolTip.CloseHot": "#333333", "ToolTip.ClosePressed": "#444444",
    "Menu.Fill": "#383838", "Menu.Border": "#454545", "Menu.HotFace": "#444444", "Menu.HotText": "#FFFFFF",
    "Menu.Separator": "#4A4A4A", "Menu.Glyph": "#FFFFFF",
    "Toolbar.HotFace": "#3A3A3A", "Toolbar.HotBorder": "#3A3A3A", "Toolbar.PressedFace": "#454545", "Toolbar.PressedBorder": "#454545",
    "Window.Border.Active": "#4A4A4A", "Window.Border.Inactive": "#3A3A3A", "Window.Caption.Back": "#303030",
    "Window.Caption.BackInactive": "#242424",
    "Window.Caption.Text": "#FFFFFF", "Window.Caption.TextInactive": "#8A8A8A",
    "Window.Button.GlyphInactive": "#8A8A8A", "Window.Button.GlyphDisabled": "#555555",
    "Window.Button.HotFace": "#444444", "Window.Button.PressedFace": "#555555",
    "Window.CloseButton.HotFace": "#444444", "Window.CloseButton.PressedFace": "#555555", "Window.CloseButton.HotGlyph": "#FFFFFF",
    "Window.Gnome.ButtonFace": "#3F3F3F", "Window.Gnome.ButtonHot": "#4A4A4A", "Window.Gnome.ButtonPressed": "#5A5A5A",
    "Window.Gnome.ButtonFaceInactive": "#2E2E2E",
})
doc("gnome-dark", "gnome-light", True,
    {"ColorScheme": "Dark", "DisplayName": "GNOME Adwaita (dark)", "Description": "WinForms-NT built-in theme: the GNOME libadwaita look (dark)."},
    gd, header="""The built-in "gnome-dark" theme: gnome-light with the libadwaita dark palette.""")
for name, pal in [("gnome-light", gl), ("gnome-dark", gd)]:
    print(name, "missing vs react-light", sorted(set(p) - set(pal)))

# ================================================================== helpers for the mobile themes
def mix(fg, bg, alpha):
    """fg drawn with opacity alpha over bg, flattened to an opaque #RRGGBB (the specs give translucent colors)."""
    f = [int(fg[i:i + 2], 16) for i in (1, 3, 5)]
    b = [int(bg[i:i + 2], 16) for i in (1, 3, 5)]
    return "#" + "".join(f"{round(fc * alpha + bc * (1 - alpha)):02X}" for fc, bc in zip(f, b))

def overlay_scrollbars(inset, hot_inset):
    """Overlay-style scroll bars: no arrows, a pill thumb that grows a little when hot."""
    a, b = inset
    c, d = hot_inset
    return {
        ", ".join(f"SCROLLBAR/1/{s}" for s in range(1, 21)): {"glyph": None, "fill": "@ScrollBar.Track", "border": None, "radius": 0, "inset": [0, 0, 0, 0]},
        "SCROLLBAR/2": {"inset": [b, a, b, a], "radius": 8},
        "SCROLLBAR/3": {"inset": [a, b, a, b], "radius": 8},
        "SCROLLBAR/2/2, SCROLLBAR/2/3": {"inset": [d, c, d, c]},
        "SCROLLBAR/3/2, SCROLLBAR/3/3": {"inset": [c, d, c, d]},
    }

def toolstrip_colors():
    """The professional ToolStrip renderer (menus, tool strips): flat colors from the palette instead of the
    gradients it computes from the system colors (see ProfessionalColorTable, "ToolStrip.<name>")."""
    flat = lambda names, color: {f"ToolStrip.msocbvcr{n}": color for n in names}
    return {
        **flat(["CBMenuBkgd", "CBGradVertBegin", "CBGradVertMiddle", "CBGradVertEnd", "CBSplitterLineLight",
                "CBGradMenuIconBkgdDroppedBegin", "CBGradMenuIconBkgdDroppedMiddle", "CBGradMenuIconBkgdDroppedEnd",
                "CBGradMenuTitleBkgdBegin", "CBGradMenuTitleBkgdEnd"], "@Menu.Fill"),
        **flat(["CBMenuBdrOuter"], "@Menu.Border"),
        **flat(["CBSplitterLine"], "@Menu.Separator"),
        **flat(["CBCtlBkgdMouseOver", "CBCtlBdrSelected", "CBGradMouseOverBegin", "CBGradMouseOverMiddle",
                "CBGradMouseOverEnd", "CBCtlBkgdSelectedMouseOver"], "@Menu.HotFace"),
        **flat(["CBCtlBdrMouseOver"], "@Toolbar.HotBorder"),
        **flat(["CBGradMouseDownBegin", "CBGradMouseDownMiddle", "CBGradMouseDownEnd", "CBGradSelectedBegin",
                "CBGradSelectedMiddle", "CBGradSelectedEnd"], "@Toolbar.PressedFace"),
        **flat(["CBCtlBkgdSelected"], "@Menu.Fill"),
        **flat(["CBGradMainMenuHorzBegin", "CBGradMainMenuHorzEnd"], "@Control"),
    }

def check_keys(palette):
    print(palette["__name"], "missing vs react-light", sorted(set(p) - set(palette)))
    del palette["__name"]

# ================================================================== Android: Material Design 3 (Material You, Android 14/15)
# The M3 baseline scheme (source color #6750A4, material-color-utilities / m3.material.io "baseline" tokens). The
# translucent state layers of M3 (hover 8%, pressed 10-12%, disabled 12%/38%) are flattened over their surface.
M3 = {
    "light": dict(primary="#6750A4", onPrimary="#FFFFFF", primaryContainer="#EADDFF", onPrimaryContainer="#21005D",
                  secondary="#625B71", secondaryContainer="#E8DEF8", onSecondaryContainer="#1D192B",
                  tertiary="#7D5260", error="#B3261E", surface="#FEF7FF", onSurface="#1D1B20",
                  onSurfaceVariant="#49454F", outline="#79747E", outlineVariant="#CAC4D0",
                  lowest="#FFFFFF", low="#F7F2FA", container="#F3EDF7", high="#ECE6F0", highest="#E6E0E9",
                  dim="#DED8E1", inverseSurface="#322F35", inverseOnSurface="#F5EFF7", inversePrimary="#D0BCFF"),
    "dark": dict(primary="#D0BCFF", onPrimary="#381E72", primaryContainer="#4F378B", onPrimaryContainer="#EADDFF",
                 secondary="#CCC2DC", secondaryContainer="#4A4458", onSecondaryContainer="#E8DEF8",
                 tertiary="#EFB8C8", error="#F2B8B5", surface="#141218", onSurface="#E6E0E9",
                 onSurfaceVariant="#CAC4D0", outline="#938F99", outlineVariant="#49454F",
                 lowest="#0F0D13", low="#1D1B20", container="#211F26", high="#2B2930", highest="#36343B",
                 dim="#141218", inverseSurface="#E6E0E9", inverseOnSurface="#322F35", inversePrimary="#6750A4"),
}

def android_palette(mode):
    c = M3[mode]
    s, on = c["surface"], c["onSurface"]
    window = c["lowest"] if mode == "light" else c["low"]
    disabled_text = mix(on, s, 0.38)
    disabled_fill = mix(on, s, 0.12)
    hover = mix(on, s, 0.08)
    pressed = mix(on, s, 0.12)
    tonal_hot = mix(c["onSecondaryContainer"], c["secondaryContainer"], 0.08)
    tonal_pressed = mix(c["onSecondaryContainer"], c["secondaryContainer"], 0.12)
    pal = system(control=s, window=window, text=on, gray=disabled_text, border=c["outlineVariant"],
                 borderStrong=c["outline"], borderStronger=c["onSurfaceVariant"], highlight=c["primary"],
                 highlightText=c["onPrimary"], info=c["inverseSurface"], infoText=c["inverseOnSurface"],
                 caption=s, captionText=on, captionInactiveText=c["onSurfaceVariant"], desktop=c["dim"],
                 workspace=c["container"])
    pal.update({
        "__name": f"android-{mode}",
        "Accent": c["primary"], "AccentDark": c["onPrimaryContainer"] if mode == "light" else c["primaryContainer"],
        "AccentLight": c["primaryContainer"], "AccentHover": mix(c["primary"], s, 0.08),
        "Muted": c["highest"], "MutedText": c["onSurfaceVariant"], "Ring": c["primary"],

        # Push buttons: tonal (secondary container); the default button is the filled (primary) button.
        "Button.Face": c["secondaryContainer"], "Button.Border": c["secondaryContainer"],
        "Button.HotFace": tonal_hot, "Button.HotBorder": tonal_hot,
        "Button.PressedFace": tonal_pressed, "Button.PressedBorder": tonal_pressed,
        "Button.DisabledFace": disabled_fill, "Button.DisabledBorder": disabled_fill,
        "Button.Text": c["onSecondaryContainer"], "Button.DisabledText": disabled_text,
        "Button.DefaultFace": c["primary"], "Button.DefaultBorder": c["primary"], "Button.DefaultText": c["onPrimary"],
        "Button.DefaultHotFace": mix(c["onPrimary"], c["primary"], 0.08),

        # Check boxes (2 px outline, filled with the primary color when checked) and radio buttons (primary ring and dot).
        "Check.Fill": "#00000000", "Check.Border": c["onSurfaceVariant"], "Check.Glyph": c["onPrimary"],
        "Check.HotBorder": on, "Check.HotGlyph": c["onPrimary"], "Check.PressedFill": pressed,
        "Check.PressedBorder": on, "Check.PressedGlyph": c["onPrimary"], "Check.DisabledFill": "#00000000",
        "Check.DisabledBorder": disabled_text, "Check.DisabledGlyph": s,
        "Check.CheckedFill": c["primary"], "Check.CheckedBorder": c["primary"],
        "Check.CheckedHotFill": mix(on, c["primary"], 0.08), "Check.CheckedDisabledFill": disabled_text,
        "Radio.CheckedFill": "#00000000", "Radio.CheckedBorder": c["primary"], "Radio.Dot": c["primary"],
        "Radio.DisabledDot": disabled_text,

        "GroupBox.Border": c["outlineVariant"], "GroupBox.Text": c["onSurfaceVariant"],

        # Outlined text fields: 4 px corners, the outline color, 2 px primary outline when focused.
        "Edit.Fill": "@Window", "Edit.ReadOnlyFill": c["low"] if mode == "light" else c["container"],
        "Edit.Border": c["outline"], "Edit.BorderHot": on, "Edit.BorderFocused": c["primary"],
        "Edit.BorderDisabled": disabled_fill,
        "ComboBox.Glyph": c["onSurfaceVariant"], "ComboBox.GlyphDisabled": disabled_text,

        "ScrollBar.Track": "@Control", "ScrollBar.Thumb": c["outlineVariant"], "ScrollBar.ThumbHot": c["outline"],
        "ScrollBar.ThumbPressed": c["onSurfaceVariant"], "ScrollBar.Arrow": c["outline"],
        "ScrollBar.ArrowDisabled": c["outlineVariant"], "ScrollBar.ArrowHotBack": "@Control",
        "ScrollBar.ArrowPressedBack": "@Control", "ScrollBar.ArrowPressed": on,

        # Linear progress indicator: primary on a secondary container track; slider: primary active track and thumb.
        "Progress.Track": c["secondaryContainer"], "Progress.Border": c["secondaryContainer"], "Progress.Fill": c["primary"],
        "Progress.Error": c["error"], "Progress.Paused": c["tertiary"],
        "TrackBar.Track": c["secondaryContainer"], "TrackBar.TrackBorder": c["secondaryContainer"],
        "TrackBar.Fill": c["primary"], "TrackBar.Active": c["primary"],
        "TrackBar.ThumbFill": c["primary"], "TrackBar.ThumbBorder": c["primary"],
        "TrackBar.ThumbHotFill": c["primary"], "TrackBar.ThumbPressedFill": c["primary"],
        "TrackBar.ThumbDisabledFill": disabled_text, "TrackBar.ThumbDisabledBorder": disabled_text,
        "TrackBar.Tick": c["outline"],
        "TrackBar.Thumb": c["primary"], "TrackBar.ThumbHot": c["primary"], "TrackBar.ThumbPressed": c["primary"],
        "TrackBar.ThumbDisabled": disabled_text,

        # Primary tabs: the label in primary and a 3 px primary indicator under the selected tab, a divider under the row.
        "Tab.Face": "@Control", "Tab.Border": c["outlineVariant"], "Tab.HotFace": hover,
        "Tab.HotBorder": c["outlineVariant"], "Tab.SelectedFace": "@Control", "Tab.Pane": "@Window",
        "Tab.Text": c["onSurfaceVariant"], "Tab.SelectedText": c["primary"], "Tab.Indicator": c["primary"],

        "Header.Face": "@Window", "Header.Separator": c["outlineVariant"], "Header.HotFace": mix(on, window, 0.08),
        "Header.HotBorder": c["outlineVariant"], "Header.PressedFace": mix(on, window, 0.12),
        "Header.SortArrow": c["onSurfaceVariant"], "Header.Text": c["onSurfaceVariant"],

        "Item.HotFace": mix(on, window, 0.08), "Item.SelectedFace": c["secondaryContainer"],
        "Item.SelectedBorder": c["secondaryContainer"], "Item.SelectedNoFocusFace": c["high"],
        "Item.SelectedText": c["onSecondaryContainer"],
        "ListView.GroupHeader": c["primary"], "ListView.GroupHeaderLine": c["outlineVariant"], "ListView.GridLine": c["high"],

        "TreeView.Glyph": c["onSurfaceVariant"], "TreeView.GlyphOpened": on, "TreeView.GlyphHot": c["primary"],

        "Status.Face": "@Control", "Status.Gripper": c["outlineVariant"],

        # Plain tooltips: inverse surface, 4 px corners.
        "ToolTip.Fill": c["inverseSurface"], "ToolTip.Border": c["inverseSurface"], "ToolTip.Text": c["inverseOnSurface"],
        "ToolTip.CloseHot": mix(c["inverseOnSurface"], c["inverseSurface"], 0.08),
        "ToolTip.ClosePressed": mix(c["inverseOnSurface"], c["inverseSurface"], 0.12),
        "ToolTip.InfoIcon": c["inversePrimary"], "ToolTip.WarningIcon": "#F9A825", "ToolTip.WarningIconGlyph": "#000000",
        "ToolTip.ErrorIcon": c["error"], "ToolTip.IconGlyph": c["inverseSurface"],

        # Menus: surface container, 4 px corners (metric Menu.CornerRadius), full-width state layer.
        "Menu.Fill": c["container"], "Menu.Border": c["outlineVariant"], "Menu.HotFace": mix(on, c["container"], 0.08),
        "Menu.HotText": on, "Menu.Separator": c["outlineVariant"], "Menu.Glyph": c["onSurfaceVariant"],

        "Toolbar.HotFace": hover, "Toolbar.HotBorder": hover, "Toolbar.PressedFace": pressed, "Toolbar.PressedBorder": pressed,

        # Window chrome (metric Window.Material): a flat surface caption, round icon buttons with a state layer.
        "Window.Border.Active": c["outlineVariant"], "Window.Border.Inactive": c["outlineVariant"],
        "Window.Caption.Back": s, "Window.Caption.BackInactive": s,
        "Window.Caption.Text": on, "Window.Caption.TextInactive": disabled_text,
        "Window.Button.Glyph": c["onSurfaceVariant"], "Window.Button.GlyphInactive": disabled_text,
        "Window.Button.GlyphDisabled": disabled_fill, "Window.Button.HotFace": hover, "Window.Button.PressedFace": pressed,
        "Window.CloseButton.HotFace": hover, "Window.CloseButton.PressedFace": pressed, "Window.CloseButton.HotGlyph": on,
        "Window.Material.ButtonHot": mix(c["onSurfaceVariant"], s, 0.08),
        "Window.Material.ButtonPressed": mix(c["onSurfaceVariant"], s, 0.12),
        **toolstrip_colors(),
    })
    return pal

m3_thumb = lambda fill: {"shape": "none", "glyph": None, "layers": [
    {"shape": "ellipse", "size": [14, 14], "fixedSize": True, "fill": fill, "border": None}]}

android_parts = {
    # Buttons: fully rounded (pill); filled default button, tonal others.
    "BUTTON/1": {"radius": 99},
    "BUTTON/5": {"radius": 99},
    # Check boxes: 2 px corners and outline. Radio buttons: 2 px ring, primary dot when checked.
    "BUTTON/3": {"radius": 2, "borderWidth": 2, "glyphThickness": 2},
    keys("BUTTON", 3, [5, 6, 7, 8, 13, 14, 15, 16]): {"glyphSize": 9},
    "BUTTON/2": {"borderWidth": 2},
    keys("BUTTON", 2, [5, 6, 7]): {"glyphSize": 5},
    "BUTTON/2/8": {"glyphSize": 5, "border": "@Radio.DisabledDot"},
    # Group boxes: an outlined card.
    "BUTTON/4": {"radius": 12},
    "EDIT/1, EDIT/3, EDIT/4, EDIT/5, EDIT/6": {"radius": 4},
    "EDIT/1/5, EDIT/3/4, EDIT/5/4, EDIT/6/3": {"borderWidth": 2},
    "COMBOBOX/4": {"radius": 4},
    # Exposed drop-down menus look like the outlined text fields.
    "COMBOBOX/5": {"fill": "@Edit.Fill", "border": "@Edit.Border", "radius": 4},
    "COMBOBOX/5/2": {"fill": "@Edit.Fill", "border": "@Edit.BorderHot"},
    "COMBOBOX/5/3": {"fill": "@Edit.Fill", "border": "@Edit.BorderFocused"},
    "COMBOBOX/5/4": {"fill": "@Edit.ReadOnlyFill", "border": "@Edit.BorderDisabled"},
    "COMBOBOX/1, COMBOBOX/6, COMBOBOX/7": {"glyphThickness": 1.6, "glyphSize": 8},
    **overlay_scrollbars((5, 2), (4, 2)),
    "PROGRESS": {"radius": 99},
    "PROGRESS/3, PROGRESS/4, PROGRESS/5, PROGRESS/6": {"radius": 99},
    "TRACKBAR/1, TRACKBAR/2": {"border": None, "radius": 2},
    ", ".join(f"TRACKBAR/{t}" for t in trackbar_thumbs): m3_thumb("@TrackBar.ThumbFill"),
    ", ".join(f"TRACKBAR/{t}/2" for t in trackbar_thumbs): m3_thumb("@TrackBar.ThumbHotFill"),
    ", ".join(f"TRACKBAR/{t}/3" for t in trackbar_thumbs): m3_thumb("@TrackBar.ThumbPressedFill"),
    ", ".join(f"TRACKBAR/{t}/5" for t in trackbar_thumbs): m3_thumb("@TrackBar.ThumbDisabledFill"),
    # Tabs: flat, a divider under the row and a 3 px indicator under the selected tab; the pane is separated by the divider.
    "TAB": {"radius": 0, "border": "@Tab.Border", "borderSides": "bottom"},
    "TAB/0/3": {"border": "@Tab.Indicator", "borderWidth": 3},
    "TAB/9": {"radius": 0, "border": "@Tab.Border", "borderSides": "top"},
    "TOOLTIP": {"radius": 4},
    "TOOLTIP/3": {"radius": 12},
    "MENU/14": {"radius": 0, "inset": [0, 0, 0, 0]},
    "TOOLBAR, MENUBAND/1": {"radius": 99},
}
android_metrics = {"Window.Material": 1, "Window.CornerRadius": 12, "ToolTip.Radius": 4, "Balloon.Radius": 12,
                   "Menu.CornerRadius": 4, "Dialog.CornerRadius": 28}

al = android_palette("light")
check_keys(al)
doc("android-light", "react-light", False,
    {"ColorScheme": "Light", "DisplayName": "Android (light)", "Description": "WinForms-NT built-in theme: Material Design 3 (Android 14/15), light."},
    al, android_parts, android_metrics,
    header="""The built-in "android-light" theme: Material Design 3 (Material You, Android 14/15) with the M3 baseline color
scheme (source #6750A4; state layers flattened). Pill-shaped buttons (filled default button, tonal others),
outlined text fields with a 2 px primary outline when focused, 2 px check box and radio outlines filled with the
primary color, primary tab indicator, rounded progress and active slider track, overlay scroll bars, 4 px menus
(metric Menu.CornerRadius), plain dark tooltips and the Material window chrome (metric Window.Material: flat
caption, title on the left, round icon buttons). Same metrics as windows11-light, so layouts do not change.""", animations=android_animations)

ad = android_palette("dark")
check_keys(ad)
doc("android-dark", "android-light", True,
    {"ColorScheme": "Dark", "DisplayName": "Android (dark)", "Description": "WinForms-NT built-in theme: Material Design 3 (Android 14/15), dark."},
    ad, header="""The built-in "android-dark" theme: android-light with the M3 baseline dark color scheme.""")

# ================================================================== iOS 26 (UIKit, Human Interface Guidelines)
# UIKit system colors: systemBlue, the grouped backgrounds, label/secondaryLabel/separator/fill colors (translucent
# ones flattened over the background they are drawn on).
IOS = {
    "light": dict(blue="#007AFF", red="#FF3B30", orange="#FF9500", yellow="#FFCC00", green="#34C759",
                  grouped="#F2F2F7", cell="#FFFFFF", label="#000000", secondaryLabel="#3C3C43", secondaryAlpha=0.6,
                  tertiaryAlpha=0.3, separator="#C6C6C8", fill="#787880", fillAlpha=0.2, tertiaryFill="#767680",
                  tertiaryFillAlpha=0.12, gray="#8E8E93", gray2="#AEAEB2", gray3="#C7C7CC", gray4="#D1D1D6",
                  gray5="#E5E5EA", menu="#F9F9F9", tip="#FFFFFF", segment="#FFFFFF"),
    "dark": dict(blue="#0A84FF", red="#FF453A", orange="#FF9F0A", yellow="#FFD60A", green="#30D158",
                 grouped="#000000", cell="#1C1C1E", label="#FFFFFF", secondaryLabel="#EBEBF5", secondaryAlpha=0.6,
                 tertiaryAlpha=0.3, separator="#38383A", fill="#787880", fillAlpha=0.36, tertiaryFill="#767680",
                 tertiaryFillAlpha=0.24, gray="#8E8E93", gray2="#636366", gray3="#48484A", gray4="#3A3A3C",
                 gray5="#2C2C2E", menu="#252525", tip="#2C2C2E", segment="#636366"),
}

def ios_palette(mode):
    c = IOS[mode]
    bg, cell, label, blue = c["grouped"], c["cell"], c["label"], c["blue"]
    ink = "#000000" if mode == "light" else "#FFFFFF"
    secondary = mix(c["secondaryLabel"], cell, c["secondaryAlpha"])
    tertiary = mix(c["secondaryLabel"], cell, c["tertiaryAlpha"])
    fill = mix(c["fill"], cell, c["fillAlpha"])
    fill_bg = mix(c["fill"], bg, c["fillAlpha"])
    tfill = mix(c["tertiaryFill"], cell, c["tertiaryFillAlpha"])
    tfill_bg = mix(c["tertiaryFill"], bg, c["tertiaryFillAlpha"])
    tinted = mix(blue, cell, 0.15)
    highlight = mix(label, cell, 0.08)
    pal = system(control=bg, window=cell, text=label, gray=tertiary if mode == "dark" else c["gray2"],
                 border=c["separator"], borderStrong=c["gray3"], borderStronger=c["gray"], highlight=blue,
                 highlightText="#FFFFFF", info=c["tip"], infoText=label, caption=bg, captionText=label,
                 captionInactiveText=secondary, desktop=bg, workspace=c["gray5"])
    pal.update({
        "__name": f"ios-{mode}",
        "Accent": blue, "AccentDark": mix("#000000", blue, 0.2), "AccentLight": tinted, "AccentHover": mix(blue, cell, 0.08),
        "Muted": tfill, "MutedText": secondary, "Ring": mix(blue, cell, 0.6),

        # Buttons: tinted (systemBlue at 15%) with a blue label; the default button is filled systemBlue.
        "Button.Face": tinted, "Button.Border": tinted, "Button.HotFace": mix(blue, cell, 0.2), "Button.HotBorder": mix(blue, cell, 0.2),
        "Button.PressedFace": mix(blue, cell, 0.28), "Button.PressedBorder": mix(blue, cell, 0.28),
        "Button.DisabledFace": fill, "Button.DisabledBorder": fill, "Button.Text": blue, "Button.DisabledText": tertiary,
        "Button.DefaultFace": blue, "Button.DefaultBorder": blue, "Button.DefaultText": "#FFFFFF",
        "Button.DefaultHotFace": mix("#FFFFFF", blue, 0.1),

        # Check boxes: round checkmarks (a gray circle, filled systemBlue with a white check); radio buttons: a blue dot.
        "Check.Fill": cell, "Check.Border": c["gray3"], "Check.Glyph": "#FFFFFF", "Check.HotBorder": c["gray"],
        "Check.HotGlyph": "#FFFFFF", "Check.PressedFill": tfill, "Check.PressedBorder": c["gray"],
        "Check.PressedGlyph": "#FFFFFF", "Check.DisabledFill": tfill, "Check.DisabledBorder": c["gray4"],
        "Check.DisabledGlyph": cell, "Check.CheckedFill": blue, "Check.CheckedBorder": blue,
        "Check.CheckedHotFill": mix("#FFFFFF", blue, 0.1), "Check.CheckedDisabledFill": mix(blue, cell, 0.35),
        "Radio.CheckedFill": blue, "Radio.CheckedBorder": blue, "Radio.Dot": "#FFFFFF", "Radio.DisabledDot": cell,

        "GroupBox.Border": c["separator"], "GroupBox.Text": secondary,

        # Text fields: rounded, white cells with a light hairline; systemBlue when focused.
        "Edit.Fill": "@Window", "Edit.ReadOnlyFill": tfill, "Edit.Border": c["gray4"], "Edit.BorderHot": c["gray3"],
        "Edit.BorderFocused": blue, "Edit.BorderDisabled": c["gray5"],
        "ComboBox.Glyph": secondary, "ComboBox.GlyphDisabled": tertiary,

        "ScrollBar.Track": "@Control", "ScrollBar.Thumb": mix(ink, bg, 0.3),
        "ScrollBar.ThumbHot": mix(ink, bg, 0.45), "ScrollBar.ThumbPressed": mix(ink, bg, 0.55),
        "ScrollBar.Arrow": c["gray"], "ScrollBar.ArrowDisabled": c["gray4"], "ScrollBar.ArrowHotBack": "@Control",
        "ScrollBar.ArrowPressedBack": "@Control", "ScrollBar.ArrowPressed": label,

        # UIProgressView and UISlider: a thin systemFill track, systemBlue progress, a white round thumb.
        "Progress.Track": fill_bg, "Progress.Border": fill_bg, "Progress.Fill": blue,
        "Progress.Error": c["red"], "Progress.Paused": c["orange"],
        "TrackBar.Track": fill_bg, "TrackBar.TrackBorder": fill_bg, "TrackBar.Fill": blue, "TrackBar.Active": blue,
        "TrackBar.ThumbFill": "#FFFFFF", "TrackBar.ThumbBorder": "#000000/16%", "TrackBar.ThumbHotFill": "#FFFFFF",
        "TrackBar.ThumbPressedFill": "#F2F2F2", "TrackBar.ThumbDisabledFill": c["gray5"] if mode == "light" else c["gray3"],
        "TrackBar.ThumbDisabledBorder": "#000000/10%", "TrackBar.Tick": c["gray3"],
        "TrackBar.Thumb": "#FFFFFF", "TrackBar.ThumbHot": "#FFFFFF", "TrackBar.ThumbPressed": "#F2F2F2",
        "TrackBar.ThumbDisabled": c["gray5"],
        "TrackBar.Shadow": "#000000/12%",

        # Segmented control look: tertiary fill segments, the selected one white (dark: gray) with a hairline.
        "Tab.Face": tfill_bg, "Tab.Border": c["separator"], "Tab.HotFace": mix(c["tertiaryFill"], bg, c["tertiaryFillAlpha"] + 0.06),
        "Tab.HotBorder": tfill_bg, "Tab.SelectedFace": c["segment"],
        "Tab.SelectedBorder": "#000000/8%" if mode == "light" else c["segment"],
        "Tab.Pane": "@Window", "Tab.Text": label, "Tab.SelectedText": label,

        "Header.Face": "@Window", "Header.Separator": c["separator"], "Header.HotFace": highlight,
        "Header.HotBorder": c["separator"], "Header.PressedFace": mix(label, cell, 0.12),
        "Header.SortArrow": secondary, "Header.Text": secondary,

        # Table rows: the system gray highlight; selection in systemBlue (as in sidebars and pickers).
        "Item.HotFace": highlight, "Item.SelectedFace": blue, "Item.SelectedBorder": blue,
        "Item.SelectedNoFocusFace": c["gray5"] if mode == "light" else c["gray4"], "Item.SelectedText": "#FFFFFF",
        "ListView.GroupHeader": secondary, "ListView.GroupHeaderLine": c["separator"], "ListView.GridLine": c["separator"],

        "TreeView.Glyph": c["gray"], "TreeView.GlyphOpened": c["gray"], "TreeView.GlyphHot": blue,

        "Status.Face": "@Control", "Status.Gripper": c["gray3"],

        "ToolTip.Fill": c["tip"], "ToolTip.Border": c["separator"], "ToolTip.Text": label,
        "ToolTip.CloseHot": tfill, "ToolTip.ClosePressed": fill, "ToolTip.InfoIcon": blue,
        "ToolTip.WarningIcon": c["yellow"], "ToolTip.WarningIconGlyph": "#000000", "ToolTip.ErrorIcon": c["red"],
        "ToolTip.IconGlyph": "#FFFFFF",

        # Context menus: 13 px corners (metric Menu.CornerRadius), full-width gray highlight.
        "Menu.Fill": c["menu"], "Menu.Border": c["separator"], "Menu.HotFace": mix(label, c["menu"], 0.1),
        "Menu.HotText": label, "Menu.Separator": c["separator"], "Menu.Glyph": label,

        "Toolbar.HotFace": tfill_bg, "Toolbar.HotBorder": tfill_bg, "Toolbar.PressedFace": fill_bg,
        "Toolbar.PressedBorder": fill_bg,

        # Window chrome (metric Window.Mac, as iPadOS 26 windows): a centered bold title and the window controls.
        "Window.Border.Active": c["separator"], "Window.Border.Inactive": c["separator"],
        "Window.Caption.Back": bg, "Window.Caption.BackInactive": bg,
        "Window.Caption.Text": label, "Window.Caption.TextInactive": secondary,
        "Window.Button.Glyph": label, "Window.Button.GlyphInactive": secondary, "Window.Button.GlyphDisabled": tertiary,
        "Window.Button.HotFace": tfill_bg, "Window.Button.PressedFace": fill_bg,
        "Window.CloseButton.HotFace": c["red"], "Window.CloseButton.PressedFace": mix("#000000", c["red"], 0.2),
        "Window.CloseButton.HotGlyph": "#FFFFFF",
        "Window.Mac.Close": "#FF5F57", "Window.Mac.CloseBorder": "#E2463F",
        "Window.Mac.Minimize": "#FEBC2E", "Window.Mac.MinimizeBorder": "#E1A116",
        "Window.Mac.Zoom": "#28C840", "Window.Mac.ZoomBorder": "#12AC28",
        "Window.Mac.Inactive": c["gray4"], "Window.Mac.InactiveBorder": c["gray3"],
        "Window.Mac.Glyph": "#000000/55%",
        **toolstrip_colors(),
    })
    return pal

ios_thumb = lambda fill, border: {"shape": "none", "glyph": None, "layers": [
    {"shape": "ellipse", "size": [16, 16], "fixedSize": True, "fill": "@TrackBar.Shadow", "border": None},
    {"shape": "ellipse", "size": [14, 14], "fixedSize": True, "fill": fill, "border": border, "borderWidth": 1}]}

ios_parts = {
    # Buttons: rounded (10 px); tinted, the default one filled.
    "BUTTON/1": {"radius": 10},
    "BUTTON/5": {"radius": 10},
    # Check boxes: round checkmarks; radio buttons: a filled blue circle with a white dot.
    "BUTTON/3": {"shape": "ellipse", "glyphThickness": 1.7},
    keys("BUTTON", 3, [5, 6, 7, 8, 13, 14, 15, 16]): {"glyphSize": 8},
    keys("BUTTON", 3, [9, 10, 11, 12]): {"glyph": "dash", "glyphSize": 6, "glyphThickness": 2},
    keys("BUTTON", 2, [5, 6, 7]): {"glyphSize": 5},
    "BUTTON/2/8": {"fill": "@Check.CheckedDisabledFill", "border": "@Check.CheckedDisabledFill", "glyphColor": "@Radio.DisabledDot", "glyphSize": 5},
    # Group boxes: an inset grouped section.
    "BUTTON/4": {"radius": 10},
    "EDIT/1, EDIT/3, EDIT/4, EDIT/5, EDIT/6": {"radius": 4},
    "COMBOBOX/4": {"radius": 4},
    # Pop-up buttons: a rounded white cell with the gray chevron.
    "COMBOBOX/5": {"fill": "@Edit.Fill", "border": "@Edit.Border", "radius": 8},
    "COMBOBOX/5/2": {"fill": "@Edit.Fill", "border": "@Edit.BorderHot"},
    "COMBOBOX/5/3": {"fill": "@Header.PressedFace", "border": "@Edit.BorderHot"},
    "COMBOBOX/5/4": {"fill": "@Edit.ReadOnlyFill", "border": "@Edit.BorderDisabled"},
    "COMBOBOX/1, COMBOBOX/6, COMBOBOX/7": {"glyphThickness": 1.7, "glyphSize": 8},
    **overlay_scrollbars((6, 2), (4, 2)),
    # Steppers: blue chevrons.
    "SPIN, PAGE": {"glyphColor": "@Accent", "glyphThickness": 1.6},
    "PROGRESS": {"radius": 99},
    "PROGRESS/3, PROGRESS/4, PROGRESS/5, PROGRESS/6": {"radius": 99},
    "TRACKBAR/1, TRACKBAR/2": {"border": None, "radius": 2},
    ", ".join(f"TRACKBAR/{t}" for t in trackbar_thumbs): ios_thumb("@TrackBar.ThumbFill", "@TrackBar.ThumbBorder"),
    ", ".join(f"TRACKBAR/{t}/2" for t in trackbar_thumbs): ios_thumb("@TrackBar.ThumbHotFill", "@TrackBar.ThumbBorder"),
    ", ".join(f"TRACKBAR/{t}/3" for t in trackbar_thumbs): ios_thumb("@TrackBar.ThumbPressedFill", "@TrackBar.ThumbBorder"),
    ", ".join(f"TRACKBAR/{t}/5" for t in trackbar_thumbs): ios_thumb("@TrackBar.ThumbDisabledFill", "@TrackBar.ThumbDisabledBorder"),
    # Tabs: segments of a segmented control (rounded, the selected one raised).
    "TAB": {"radius": 7, "borderSides": "left,top,right,bottom", "border": None},
    "TAB/0/3": {"border": "@Tab.SelectedBorder"},
    "TAB/9": {"radius": 10},
    "TOOLTIP": {"radius": 10},
    "TOOLTIP/3": {"radius": 13},
    "MENU/14": {"radius": 0, "inset": [0, 0, 0, 0]},
    "LISTVIEW/1, TREEVIEW/1": {"radius": 6},
    "TOOLBAR, MENUBAND/1": {"radius": 8},
}
# iOS alerts center their title and message, with buttons of equal width (the GNOME dialog layout: Dialog.Style 4).
ios_metrics = {"Window.Mac": 1, "Window.CornerRadius": 12, "ToolTip.Radius": 10, "Balloon.Radius": 13,
               "Menu.CornerRadius": 13, "Dialog.Style": 4, "Dialog.CornerRadius": 14, "Glass": 1, "GlassCornerRadius": 23}

il = ios_palette("light")
check_keys(il)
doc("ios-light", "react-light", False,
    {"ColorScheme": "Light", "DisplayName": "iOS (light)", "Description": "WinForms-NT built-in theme: the iOS 26 (UIKit) look, light."},
    il, ios_parts, ios_metrics,
    header="""The built-in "ios-light" theme: the iOS 26 / UIKit look (Human Interface Guidelines system colors: systemBlue
#007AFF, the systemGroupedBackground #F2F2F7 with white cells, #C6C6C8 separators, label colors; translucent fills
flattened). Tinted 10 px buttons with a filled systemBlue default button, rounded white text fields, round
checkmark check boxes, segmented-control tabs, thin progress and slider tracks with a white round thumb, 13 px
context menus (metric Menu.CornerRadius), overlay scroll bars, centered alerts (Dialog.Style) and the window controls
of iPadOS 26 windows (metric Window.Mac). Same metrics as windows11-light, so layouts do not change.""", animations=ios_animations)

idk = ios_palette("dark")
check_keys(idk)
doc("ios-dark", "ios-light", True,
    {"ColorScheme": "Dark", "DisplayName": "iOS (dark)", "Description": "WinForms-NT built-in theme: the iOS 26 (UIKit) look, dark."},
    idk, header="""The built-in "ios-dark" theme: ios-light with the UIKit dark system colors (systemBlue #0A84FF, black grouped
background with #1C1C1E cells, #38383A separators).""")

# ================================================================== Neumorphic (soft UI)
# One matte surface, lit from the top left: raised parts can be pressed, inset parts (wells) hold content or state. The
# depth is soft shadows (the "shadows" of the part styles), a light one toward the light and a dark one away from it.
# Text never relies on the shadows: ink, muted and accent text have a contrast of at least 4.5:1 on their surfaces
# (ThemeTests.NeumorphicThemes_TextContrast). The accent as it is, orange, fills switches, sliders and progress bars.
NEUMORPHIC = {
    "light": dict(base="#E3E6ED", face="#ECEFF4", hot="#F4F6F9", pressed="#DDE1E9", disabled="#E6E9EF", line="#D3D8E2",
                  lineStrong="#B9C1CE", ink="#13161B", muted="#555C69", faint="#8D95A3", gray="#5F6674", accent="#FF6B2B",
                  accentHot="#FF7E45", accentText="#A83A08", accentSoft="#F9D5C5", switchOn="#E3E6ED", light="#FFFFFF", dark="#8593AB",
                  lightRaised=90, darkRaised=62, lightInset=85, darkInset=60, filled="#BF450D",
                  red="#C22F2F", redText="#A32020", redSoft="#F3D3D3", green="#238551", greenText="#17663B", greenSoft="#CFE8DA",
                  yellow="#D9920A", yellowText="#7A4D00", yellowSoft="#F6E3BC", blue="#2F6FD0"),
    "dark": dict(base="#24272E", face="#2C3038", hot="#343943", pressed="#202329", disabled="#282B32", line="#363B45",
                 lineStrong="#4C5360", ink="#ECEFF4", muted="#A6AEBC", faint="#6F7786", gray="#8F97A6", accent="#FF6B2B",
                 accentHot="#FF7E45", accentText="#FF9A6C", accentSoft="#5A3322", switchOn="#4A3028", light="#5A6373", dark="#07080A",
                 lightRaised=45, darkRaised=75, lightInset=35, darkInset=75, filled="#BF450D",
                 red="#E5534B", redText="#FF9B94", redSoft="#4D2A2C", green="#3FA56B", greenText="#7FD6A3", greenSoft="#234234",
                 yellow="#E0A030", yellowText="#F2C46B", yellowSoft="#48391F", blue="#5B96EE"),
}

def neumorphic_palette(mode):
    c = NEUMORPHIC[mode]
    base, face, ink = c["base"], c["face"], c["ink"]
    clear = "#00000000"
    pal = system(control=base, window=base, text=ink, gray=c["gray"], border=c["line"], borderStrong=c["lineStrong"],
                 borderStronger=c["faint"], highlight=c["accentSoft"], highlightText=ink, info=face, infoText=ink,
                 caption=base, captionText=ink, captionInactiveText=c["muted"], desktop=base, workspace=c["pressed"])
    pal["HotTrack"] = c["accentText"]
    pal.update({
        "__name": f"neumorphic-{mode}",
        # The light and the shade of raised and inset parts.
        "Shadow.Light": f"{c['light']}/{c['lightRaised']}%", "Shadow.Dark": f"{c['dark']}/{c['darkRaised']}%",
        "Shadow.InnerLight": f"{c['light']}/{c['lightInset']}%", "Shadow.InnerDark": f"{c['dark']}/{c['darkInset']}%",

        "Accent": c["accent"], "AccentDark": c["accentText"], "AccentLight": c["accentSoft"],
        "AccentHover": mix(c["accent"], face, 0.12), "Muted": c["pressed"], "MutedText": c["muted"],
        "Ring": mix(c["accent"], base, 0.6),

        "Button.Face": face, "Button.Border": clear, "Button.HotFace": c["hot"], "Button.HotBorder": clear,
        "Button.PressedFace": c["pressed"], "Button.PressedBorder": clear, "Button.DisabledFace": c["disabled"],
        "Button.DisabledBorder": c["line"], "Button.Text": ink, "Button.DisabledText": c["faint"],
        "Button.DefaultFace": face, "Button.DefaultBorder": clear, "Button.DefaultText": c["accentText"],
        "Button.DefaultHotFace": c["hot"],
        "ModernButton.Border": c["line"], "ModernButton.HotBorder": c["line"], "ModernButton.PressedBorder": c["lineStrong"],

        "Check.Fill": base, "Check.Border": c["lineStrong"], "Check.Glyph": c["accentText"], "Check.HotBorder": c["faint"],
        "Check.HotGlyph": c["accentText"], "Check.PressedFill": c["pressed"], "Check.PressedBorder": c["faint"],
        "Check.PressedGlyph": c["accentText"], "Check.DisabledFill": base, "Check.DisabledBorder": c["line"],
        "Check.DisabledGlyph": c["faint"], "Check.CheckedFill": base, "Check.CheckedBorder": c["lineStrong"],
        "Check.CheckedHotFill": base, "Check.CheckedDisabledFill": base,
        "Radio.CheckedFill": base, "Radio.CheckedBorder": c["lineStrong"], "Radio.Dot": c["accent"],
        "Radio.DisabledDot": c["faint"],

        # Switches: a well with a raised knob, orange when on.
        "Switch.Fill": base, "Switch.Border": c["line"], "Switch.Thumb": face, "Switch.HotFill": base,
        "Switch.HotBorder": c["lineStrong"], "Switch.HotThumb": c["hot"], "Switch.PressedFill": c["pressed"],
        "Switch.DisabledFill": base, "Switch.DisabledBorder": c["line"], "Switch.DisabledThumb": c["disabled"],
        "Switch.OnFill": c["switchOn"], "Switch.OnHotFill": c["switchOn"], "Switch.OnPressedFill": c["switchOn"],
        "Switch.OnThumb": c["accent"], "Switch.OnHotThumb": c["accentHot"], "Switch.OnDisabledFill": base,
        "Switch.OnDisabledThumb": mix(c["accent"], base, 0.45),

        "GroupBox.Border": c["line"], "GroupBox.Text": ink,

        "Edit.Fill": "@Window", "Edit.ReadOnlyFill": c["disabled"], "Edit.Border": c["line"], "Edit.BorderHot": c["lineStrong"],
        "Edit.BorderFocused": c["accent"], "Edit.BorderDisabled": c["line"],
        "ComboBox.Glyph": c["muted"], "ComboBox.GlyphDisabled": c["faint"],

        "ScrollBar.Track": base, "ScrollBar.Thumb": face, "ScrollBar.ThumbHot": c["hot"], "ScrollBar.ThumbPressed": c["pressed"],
        "ScrollBar.Arrow": c["muted"], "ScrollBar.ArrowDisabled": c["lineStrong"], "ScrollBar.ArrowHotBack": base,
        "ScrollBar.ArrowPressedBack": base, "ScrollBar.ArrowPressed": ink,

        "Progress.Track": base, "Progress.Border": c["line"], "Progress.Fill": c["accent"],
        "Progress.Error": c["red"], "Progress.Paused": c["yellow"],
        "TrackBar.Track": base, "TrackBar.TrackBorder": c["line"], "TrackBar.Fill": c["accent"], "TrackBar.Active": c["accent"],
        "TrackBar.ThumbFill": face, "TrackBar.ThumbBorder": c["line"], "TrackBar.ThumbHotFill": c["hot"],
        "TrackBar.ThumbPressedFill": c["pressed"], "TrackBar.ThumbDisabledFill": c["disabled"],
        "TrackBar.ThumbDisabledBorder": c["line"], "TrackBar.Tick": c["lineStrong"],
        "TrackBar.Thumb": face, "TrackBar.ThumbHot": c["hot"], "TrackBar.ThumbPressed": c["pressed"],
        "TrackBar.ThumbDisabled": c["disabled"],

        "Tab.Face": clear, "Tab.Border": clear, "Tab.HotFace": c["pressed"], "Tab.HotBorder": clear,
        "Tab.SelectedFace": face, "Tab.Pane": base, "Tab.Text": c["muted"], "Tab.SelectedText": ink,

        "Header.Face": "@Window", "Header.Separator": c["line"], "Header.HotFace": face, "Header.HotBorder": c["line"],
        "Header.PressedFace": c["pressed"], "Header.SortArrow": c["muted"], "Header.Text": c["muted"],

        "Item.HotFace": c["pressed"], "Item.SelectedFace": face, "Item.SelectedBorder": clear,
        "Item.SelectedNoFocusFace": c["pressed"], "Item.SelectedText": c["accentText"],
        "TreeView.Glyph": c["muted"], "TreeView.GlyphOpened": ink, "TreeView.GlyphHot": c["accentText"],

        "Status.Face": "@Control", "Status.Gripper": c["lineStrong"],

        "ToolTip.Fill": face, "ToolTip.Border": c["lineStrong"], "ToolTip.Text": ink, "ToolTip.CloseHot": c["pressed"],
        "ToolTip.ClosePressed": c["line"], "ToolTip.InfoIcon": c["blue"], "ToolTip.WarningIcon": c["yellow"],
        "ToolTip.WarningIconGlyph": "#000000", "ToolTip.ErrorIcon": c["red"], "ToolTip.IconGlyph": "#FFFFFF",

        "Menu.Fill": face, "Menu.Border": c["line"], "Menu.HotFace": c["pressed"], "Menu.HotText": ink,
        "Menu.Separator": c["line"], "Menu.Glyph": ink,
        "Toolbar.HotFace": face, "Toolbar.HotBorder": c["line"], "Toolbar.PressedFace": c["pressed"],
        "Toolbar.PressedBorder": c["line"],

        # Window chrome (metric Window.Gnome): the title on the surface, raised round buttons on the right.
        "Window.Border.Active": c["lineStrong"], "Window.Border.Inactive": c["line"],
        "Window.Caption.Back": base, "Window.Caption.BackInactive": base,
        "Window.Caption.Text": ink, "Window.Caption.TextInactive": c["muted"],
        "Window.Button.Glyph": c["muted"], "Window.Button.GlyphInactive": c["faint"], "Window.Button.GlyphDisabled": c["lineStrong"],
        "Window.Button.HotFace": c["hot"], "Window.Button.PressedFace": c["pressed"],
        "Window.CloseButton.HotFace": c["hot"], "Window.CloseButton.PressedFace": c["pressed"],
        "Window.CloseButton.HotGlyph": c["accentText"],
        "Window.Gnome.ButtonFace": face, "Window.Gnome.ButtonHot": c["hot"], "Window.Gnome.ButtonPressed": c["pressed"],
        "Window.Gnome.ButtonFaceInactive": face,

        # The modern controls: the same surface, and the accent as their primary color.
        "Modern.FocusRing": c["accent"],
        "ChipLabel.Primary": c["accentText"], "ChipLabel.PrimarySoft": c["accentSoft"], "ChipLabel.PrimaryFilled": c["filled"],
        "ChipLabel.Success": c["greenText"], "ChipLabel.SuccessSoft": c["greenSoft"],
        "ChipLabel.Warning": c["yellowText"], "ChipLabel.WarningSoft": c["yellowSoft"],
        "ChipLabel.Danger": c["redText"], "ChipLabel.DangerSoft": c["redSoft"],
        "ChipLabel.Neutral": c["muted"], "ChipLabel.NeutralSoft": face,
        "SegmentedButton.Track": c["pressed"], "SegmentedButton.Border": c["line"], "SegmentedButton.Selected": face,
        "SegmentedButton.Text": c["muted"], "SegmentedButton.Primary": c["filled"],
        "MeterBar.Track": c["pressed"], "RadialGauge.Track": c["pressed"], "KpiPanel.Track": c["pressed"],
        "KanbanBoard.ProgressTrack": c["pressed"], "DataGridViewVisualCell.Track": c["pressed"],
        "KpiPanel.Background": face, "KpiPanel.Border": c["line"], "KanbanBoard.Card": face, "KanbanBoard.Border": c["line"],
        "GanttView.Background": base, "GanttView.Border": c["line"], "GanttView.Bar.Primary": c["accent"],
        "SchedulerView.Background": base, "SchedulerView.Border": c["line"], "ChartView.Background": base,
        "OrgChart.Background": base, "OrgChart.Border": c["line"], "MapView.Background": base, "MapView.Border": c["line"],
        "Stepper.Track": c["lineStrong"], "Stepper.Muted": c["muted"], "Stepper.Text": ink, "Stepper.Success": c["green"],
        "ActionCard.Primary": c["accentText"], "DiffViewer.Primary": c["accentText"], "ChatBox.Accent": c["filled"],
        "Markdown.Accent": c["accentText"],
        **{f"{n}.Primary": c["filled"] for n in ["DropZone", "QueryBuilder", "Stepper", "Timeline"]},
        **{f"{n}.Primary": c["accent"] for n in ["ChartView", "DataGridViewVisualCell", "HeatmapCalendar", "KanbanBoard",
                                                "KpiPanel", "MapView", "MeterBar", "OrgChart", "RadialGauge", "SchedulerView", "Sparkline"]},
        "MediaPlayerView.Accent": c["accent"],
        **toolstrip_colors(),
        "Calendar.Back": face, "Calendar.SelectedBack": c["hot"], "Calendar.SelectedText": c["accentText"],
        "Calendar.TitleBack": "@Calendar.Back", "Calendar.DayOfWeekText": c["muted"], "Calendar.HotBack": c["pressed"],
        "Calendar.PressedBack": c["pressed"], "Calendar.Arrow": c["muted"],
    })
    return pal

def raised(x=3, y=3.5, blur=6.5):
    return [{"x": -x, "y": -x, "blur": blur - 0.5, "color": "@Shadow.Light"}, {"x": x, "y": y, "blur": blur, "color": "@Shadow.Dark"}]

def inset(distance=2, blur=4.5):
    return [{"inner": True, "x": -distance, "y": -distance, "blur": blur, "color": "@Shadow.InnerLight"},
            {"inner": True, "x": distance, "y": distance, "blur": blur, "color": "@Shadow.InnerDark"}]

# Raised controls keep a pixel of their bounds; their shadows continue around them (NTHalo).
RAISED_INSET = [1, 1, 1, 1]
CARD = raised(4, 5, 9)
WELL = {"shadows": inset()}
# A selected row: a key on the surface of the list.
ROW = {"inset": [2, 1, 3, 2], "shadows": raised(1, 1.5, 2.5)}

neumorphic_thumb = lambda fill: {"shape": "none", "glyph": None, "layers": [
    {"shape": "ellipse", "size": [15, 15], "fixedSize": True, "fill": fill, "border": "@TrackBar.ThumbBorder", "shadows": raised(1.5, 2, 3.5)}]}

neumorphic_parts = {
    # Push buttons: raised pills; pressed (and checked) they sink into the surface.
    "BUTTON/1": {"radius": 9, "inset": RAISED_INSET, "shadows": raised()},
    "BUTTON/1/3": {"shadows": inset()},
    "BUTTON/1/4": {"shadows": []},
    "BUTTON/5": {"radius": 9, "inset": RAISED_INSET, "shadows": raised()},
    # Check boxes and radio buttons: small wells with an orange mark.
    "BUTTON/3": {"radius": 4, "glyphThickness": 2, "shadows": inset(1, 1.5)},
    "BUTTON/2": {"shadows": inset(1, 1.5)},
    keys("BUTTON", 2, [5, 6, 7]): {"glyphSize": 7},
    "BUTTON/2/8": {"glyphSize": 7},
    "TOGGLESWITCH/1": {"shadows": inset(1.5, 3)},
    "TOGGLESWITCH/2": {"shadows": raised(1, 1.5, 3)},
    # Group boxes: a raised outline.
    "BUTTON/4": {"radius": 12, "inset": [1, 0, 1, 1], "shadows": CARD},

    "EDIT/1, EDIT/3, EDIT/4, EDIT/5, EDIT/6": {"radius": 7, **WELL},
    "COMBOBOX/4": {"radius": 7, **WELL},
    "COMBOBOX/5": {"radius": 9, "inset": RAISED_INSET, "shadows": raised()},
    "COMBOBOX/5/3": {"shadows": inset()},
    "COMBOBOX/5/4": {"shadows": []},
    "COMBOBOX/1, COMBOBOX/6, COMBOBOX/7": {"glyphThickness": 1.6, "glyphSize": 8},

    # Scroll bars: a raised pill in a groove.
    ", ".join(f"SCROLLBAR/1/{s}" for s in range(1, 21)): {"glyph": None, "fill": "@ScrollBar.Track", "border": None, "radius": 0, "inset": [0, 0, 0, 0]},
    "SCROLLBAR/2": {"inset": [2, 3, 3, 4], "radius": 8, "shadows": raised(0.5, 1, 2)},
    "SCROLLBAR/3": {"inset": [3, 2, 4, 3], "radius": 8, "shadows": raised(0.5, 1, 2)},
    "SCROLLBAR/2/2, SCROLLBAR/2/3": {"inset": [2, 3, 3, 4]},
    "SCROLLBAR/3/2, SCROLLBAR/3/3": {"inset": [3, 2, 4, 3]},

    "PROGRESS": {"radius": 99, "border": "@Progress.Border", "shadows": inset(), "contentMargins": [3, 3, 3, 3]},
    "PROGRESS/3, PROGRESS/4, PROGRESS/5, PROGRESS/6": {"radius": 99, "shadows": []},
    "TRACKBAR/1, TRACKBAR/2": {"border": "@TrackBar.TrackBorder", "radius": 3, "inset": [-2, -2, -2, -2], "shadows": inset(1, 1.5)},
    ", ".join(f"TRACKBAR/{t}" for t in trackbar_thumbs): neumorphic_thumb("@TrackBar.ThumbFill"),
    ", ".join(f"TRACKBAR/{t}/2" for t in trackbar_thumbs): neumorphic_thumb("@TrackBar.ThumbHotFill"),
    ", ".join(f"TRACKBAR/{t}/3" for t in trackbar_thumbs): neumorphic_thumb("@TrackBar.ThumbPressedFill"),
    ", ".join(f"TRACKBAR/{t}/5" for t in trackbar_thumbs): neumorphic_thumb("@TrackBar.ThumbDisabledFill"),

    # Tabs: the selected one is a raised pill above a raised pane.
    "TAB": {"radius": 8, "borderSides": "left,top,right,bottom", "border": None},
    "TAB/0/3": {"inset": [2, 2, 2, 3], "shadows": raised(1.5, 2, 4)},
    "TAB/9": {"radius": 10, "inset": [1, 1, 1, 1], "border": "@GroupBox.Border", "shadows": CARD},

    # Rows: the selected one is raised, as a key.
    "LISTVIEW/1, TREEVIEW/1": {"radius": 6},
    "LISTVIEW/1/3, TREEVIEW/1/3, LISTVIEW/1/6, TREEVIEW/1/6, LISTVIEW/1/5": ROW,
    "TREEVIEW/1/3, TREEVIEW/1/5, TREEVIEW/1/6": {"inset": [0, 1, 1, 2]},
    "LISTVIEW/1/5, TREEVIEW/1/5": {"shadows": ROW["shadows"], "fill": "@Item.SelectedFace"},
    "LISTBOX/5/3": {**ROW, "inset": [0, 1, 3, 2], "fill": "@Item.SelectedFace", "border": None, "radius": 5, "textColor": "@ControlText"},
    "DATAGRIDVIEW/1/3": {**ROW, "fill": "@Item.SelectedFace", "border": None, "radius": 7, "textColor": "@Item.SelectedText"},

    # The calendar: a raised card, with the selected days as a key.
    "MONTHCAL/1": {"fill": "@Calendar.Back", "border": None, "radius": 14, "inset": RAISED_INSET, "shadows": CARD},
    "MONTHCAL/5": {"border": None, "radius": 6, "inset": [1, 0, 1, 1]},
    "MONTHCAL/5/1": {**ROW, "fill": "@Calendar.SelectedBack"},
    "MONTHCAL/5/2": {"fill": "@Calendar.HotBack"},
    "MONTHCAL/5/5": {"fill": "#00000000", "border": "@Calendar.TodayBorder"},

    # Tool strips: a raised bar; a pressed or checked button sinks into it.
    "TOOLSTRIP/1": {"fill": "@Button.Face", "border": None, "radius": 9, "inset": RAISED_INSET, "shadows": raised()},
    "TOOLSTRIP/2": {"border": None, "radius": 6, "inset": [2, 3, 2, 3], "textColor": "@ControlText"},
    "TOOLSTRIP/2/2": {"fill": "@Button.HotFace", "shadows": raised(0.5, 1, 1.5)},
    "TOOLSTRIP/2/3, TOOLSTRIP/2/5, TOOLSTRIP/2/6": {"fill": "@Button.PressedFace", "shadows": inset(1, 2)},
    "TOOLSTRIP/2/5, TOOLSTRIP/2/6": {"textColor": "@Item.SelectedText"},

    "TOOLTIP": {"radius": 7},
    "TOOLTIP/3": {"radius": 12},
    "MENU/14": {"radius": 6, "inset": [4, 0, 4, 0], "shadows": inset(1, 1.5)},
    "MENU/14/1, MENU/14/3, MENU/14/4": {"shadows": []},
    "TOOLBAR, MENUBAND/1": {"radius": 7},
    "WINDOW/18": {"shadows": raised(1, 1.5, 2.5)},
    "WINDOW/18/3": {"shadows": inset(1.5, 3)},
    "WINDOW/18/4": {"shadows": []},
}
neumorphic_metrics = {"Window.Gnome": 1, "Window.CornerRadius": 14, "ToolTip.Radius": 7, "Balloon.Radius": 12,
                      "Menu.CornerRadius": 10, "Dialog.CornerRadius": 18}

nl = neumorphic_palette("light")
check_keys(nl)
doc("neumorphic-light", "react-light", False,
    {"ColorScheme": "Light", "DisplayName": "Neumorphic (light)", "Description": "WinForms-NT built-in theme: neumorphism (soft UI), raised and inset parts of one matte surface, light."},
    nl, neumorphic_parts, neumorphic_metrics,
    header="""The built-in "neumorphic-light" theme: neumorphism (soft UI). Everything is one matte surface lit from the top
left: raised parts (buttons, thumbs, the selected tab and row) can be pressed, inset parts (text fields, lists,
check boxes, tracks) hold content or state. The depth is soft shadows ("shadows" of the part styles, palette names
Shadow.*), the accent an orange (#FF6B2B). Text does not rely on the shadows: its contrast is at least 4.5:1. Same
metrics as windows11-light, so layouts do not change.""", animations=gnome_animations)

nd = neumorphic_palette("dark")
check_keys(nd)
doc("neumorphic-dark", "neumorphic-light", True,
    {"ColorScheme": "Dark", "DisplayName": "Neumorphic (dark)", "Description": "WinForms-NT built-in theme: neumorphism (soft UI), raised and inset parts of one matte surface, dark."},
    nd, header="""The built-in "neumorphic-dark" theme: neumorphic-light on a dark matte surface.""")
