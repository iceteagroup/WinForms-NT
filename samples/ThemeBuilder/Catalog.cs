// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace ThemeBuilder;

/// <summary>What the builder knows about the names of a theme: groups, descriptions, names the engine reads that a base theme may not define.</summary>
internal static class Catalog
{
    /// <summary>The group of a name in the lists: "System" for the system colors, else the prefix before the first dot.</summary>
    internal static string Group(ThemeSection section, string name)
    {
        if (section == ThemeSection.Palette && Enum.TryParse(name, out KnownColor known) && Color.FromKnownColor(known).IsSystemColor)
        {
            return "System colors";
        }

        if (section == ThemeSection.Parts)
        {
            int slash = name.IndexOfAny(['/', ',', '.']);
            return slash < 0 ? name : name[..slash];
        }

        int dot = name.IndexOf('.');
        return dot < 0 ? "General" : name[..dot];
    }

    /// <summary>Names the theme engine reads with a default in code, so that a base theme may not list them.</summary>
    internal static IReadOnlyDictionary<string, string> KnownMetrics { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Window.CaptionHeight"] = "Caption bar height (top non-client = caption + border).",
        ["Window.ToolCaptionHeight"] = "Caption height of tool windows.",
        ["Window.MdiChildCaptionHeight"] = "Caption height of MDI children.",
        ["Window.MaximizedCaptionHeight"] = "Caption height of a maximized top-level form.",
        ["Window.MinimizedCaptionButtonWidth"] = "Caption buttons of a minimized MDI child.",
        ["Window.BorderWidth"] = "The visible window border.",
        ["Window.ResizeMargin"] = "Invisible resize margin outside the border.",
        ["Window.ResizeMarginMaximized"] = "Resize margin of a maximized form.",
        ["Window.FixedMargin"] = "Invisible margin of fixed borders.",
        ["Window.CaptionButtonWidth"] = "Caption button width.",
        ["Window.ToolCaptionButtonWidth"] = "Caption button width of tool windows.",
        ["Window.CaptionButtonHeight"] = "Caption button height (0 fills the caption).",
        ["Window.CaptionButtonGlyphSize"] = "Minimize/maximize/close glyph size.",
        ["Window.ToolCaptionButtonGlyphSize"] = "Glyph size of tool windows.",
        ["Window.CaptionButtonGlyphRadius"] = "Not 0: the Windows 11 glyphs.",
        ["Window.CaptionIconSize"] = "Caption icon size.",
        ["Window.CaptionIconLeft"] = "Icon offset from the left border.",
        ["Window.CaptionTitleLeft"] = "Title offset without an icon.",
        ["Window.CaptionTitleGap"] = "Space between the icon and the title.",
        ["Window.TitleAlignment"] = "0 left, 1 centered.",
        ["Window.CornerRadius"] = "Rounded window corners.",
        ["Window.Classic"] = "1: the classic 3D window chrome.",
        ["Window.Mac"] = "1: the macOS chrome (traffic lights).",
        ["Window.Gnome"] = "1: the GNOME header bar.",
        ["Window.Material"] = "1: the Material Design 3 chrome.",
        ["Menu.Fluent"] = "1: Windows 11 menus and drop-down lists.",
        ["Menu.CornerRadius"] = "Rounded drop-down menus.",
        ["Menu.Fluent.ItemRadius"] = "Corner radius of the menu highlight.",
        ["Menu.Fluent.ItemInset"] = "Horizontal inset of the menu highlight.",
        ["Menu.Fluent.ListItemPadding"] = "Room above and below combo box list rows.",
        ["Dialog.Style"] = "Managed dialogs: 1 Windows, 2 classic, 3 macOS, 4 GNOME.",
        ["Dialog.CornerRadius"] = "Corners of dialog cards on phones.",
        ["ScrollBar.Fluent"] = "1: Windows 11 scroll bars.",
        ["ScrollBar.FluentThickness"] = "Thumb width of expanded Fluent scroll bars.",
        ["ScrollBar.FluentCollapsedThickness"] = "Width of collapsed Fluent scroll bars.",
        ["ScrollBar.Size"] = "Scroll bar size.",
        ["CheckBox.Size"] = "Check box and radio button glyph size.",
        ["ToggleSwitch.TextGap"] = "Gap between a toggle switch and its text.",
        ["ToggleSwitch.Duration"] = "Toggle switch animation (ms).",
        ["ToolTip.Radius"] = "Tooltip corners.",
        ["Balloon.Radius"] = "Balloon tooltip corners.",
        ["ControlPaint.Classic"] = "1: ControlPaint draws the classic frames.",
        ["Text.ClearType"] = "1: ClearType text at 100 % (Win32).",
        ["Text.EnhancedContrast"] = "DirectWrite enhanced contrast in % (Win32).",
        ["Icon.DarkAdapt"] = "0: do not adapt dark line-art icons in dark themes.",
    };

    internal static IReadOnlyDictionary<string, string> KnownFonts { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Window.Title"] = "The window title (\"Family, 9pt[, Bold]\").",
    };

    internal static IReadOnlyDictionary<string, string> KnownAnimations { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Form.Show"] = "A top-level form is shown.",
        ["Form.Close"] = "A top-level form closes or hides.",
        ["Menu.Open"] = "A menu or context menu opens.",
        ["Menu.Close"] = "A menu or context menu closes.",
        ["Dropdown.Open"] = "A drop-down opens (combo box list, date picker...).",
        ["Dropdown.Close"] = "A drop-down closes.",
        ["ToolTip.Show"] = "A tooltip appears.",
        ["ToolTip.Hide"] = "A tooltip disappears.",
    };

    internal static IReadOnlyDictionary<string, string> KnownInfo { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["DisplayName"] = "The name shown to users.",
        ["Description"] = "What the theme is.",
        ["Author"] = "Who made it.",
        ["Company"] = "",
        ["Copyright"] = "",
        ["Url"] = "",
        ["Version"] = "",
        ["ColorScheme"] = "Light or Dark.",
    };

    /// <summary>Animations to pick from (docs/ANIMATIONS.md).</summary>
    internal static string[] AnimationPresets { get; } =
    [
        "none",
        "fade-in 150ms ease-out",
        "fade-out 100ms linear",
        "zoom-in 167ms cubic-bezier(0.1, 0.9, 0.2, 1)",
        "zoom-out 150ms cubic-bezier(0.7, 0, 1, 0.5)",
        "slide-in-down-subtle 167ms cubic-bezier(0.1, 0.9, 0.2, 1)",
        "slide-out-up-subtle 150ms ease-in",
        "slide-in-up-subtle 300ms cubic-bezier(0.05, 0.7, 0.1, 1)",
        "slide-out-down-subtle 200ms cubic-bezier(0.3, 0, 0.8, 0.15)",
        "slide-in-up 350ms cubic-bezier(0.32, 0.72, 0, 1)",
        "slide-out-down 300ms cubic-bezier(0.32, 0.72, 0, 1)",
        "zoom-in 250ms spring(300, 22)",
    ];

    /// <summary>The description of a name, or an empty string.</summary>
    internal static string Describe(ThemeSection section, string name)
    {
        IReadOnlyDictionary<string, string>? known = section switch
        {
            ThemeSection.Metrics => KnownMetrics,
            ThemeSection.Fonts => KnownFonts,
            ThemeSection.Animations => KnownAnimations,
            ThemeSection.Info => KnownInfo,
            _ => null,
        };
        return known is not null && known.TryGetValue(name, out string? text) ? text : string.Empty;
    }

    /// <summary>The names to offer for a section: the known ones the base theme does not list.</summary>
    internal static IEnumerable<string> Extra(ThemeSection section) => section switch
    {
        ThemeSection.Metrics => KnownMetrics.Keys,
        ThemeSection.Fonts => KnownFonts.Keys,
        ThemeSection.Animations => KnownAnimations.Keys,
        ThemeSection.Info => KnownInfo.Keys,
        _ => [],
    };
}
