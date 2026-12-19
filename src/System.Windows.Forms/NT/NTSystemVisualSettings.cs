// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// Internal stand-ins for the .NET 11 SystemVisualSettings API (not part of the .NET 10 surface WinForms-NT
// implements): the high contrast state for the VisualStylesMode code of Control, and the metrics the .NET 11 modern
// controls (VisualStylesMode.Net11) are drawn with.

internal sealed class SystemVisualSettings
{
    internal SystemVisualSettings(bool highContrastEnabled) => HighContrastEnabled = highContrastEnabled;

    internal bool HighContrastEnabled { get; }

    /// <summary>The width and height of focus borders (SPI_GETFOCUSBORDERWIDTH/HEIGHT: 1 pixel).</summary>
    internal Size FocusBorderMetrics => new(1, 1);

    /// <summary>The text scale factor of the accessibility settings (WinForms-NT: 1).</summary>
    internal float TextScaleFactor => 1f;

    /// <summary>The accent color: the theme's (the modern controls' focus underline).</summary>
    internal Color AccentColor => NTTheme.Accent;
}

internal sealed class SystemVisualSettingsChangedEventArgs : EventArgs
{
    internal SystemVisualSettingsChangedEventArgs(SystemVisualSettings oldSettings, SystemVisualSettings newSettings)
    {
        OldSettings = oldSettings;
        NewSettings = newSettings;
    }

    internal SystemVisualSettings OldSettings { get; }

    internal SystemVisualSettings NewSettings { get; }
}

internal static class SystemVisualSettingsTracker
{
    internal static SystemVisualSettings CurrentSettings => new(SystemInformation.HighContrast);
}

public sealed partial class Application
{
    /// <summary>The system visual settings (internal stand-in for the .NET 11 Application.SystemVisualSettings).</summary>
    internal static SystemVisualSettings SystemVisualSettings => SystemVisualSettingsTracker.CurrentSettings;
}
