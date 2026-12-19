// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

// WinForms-NT extension: overlay (mobile) scroll bars (see docs/ARCHITECTURE.md). Not part of the Windows Forms API.
public sealed partial class Application
{
    private static ScrollBarMode s_scrollBarMode;

    /// <summary>
    ///  How scrollable controls present their scroll bars. <see cref="ScrollBarMode.Auto"/> (the default) follows the
    ///  platform (<see cref="Platform.IPlatform.PrefersOverlayScrollBars"/>): overlay indicators on mobile platforms,
    ///  classic scroll bars on desktops.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   In overlay mode, the scroll bars of <see cref="ScrollableControl"/> (panels, forms, user controls),
    ///   <see cref="TextBox"/>, <see cref="ListBox"/>, <see cref="TreeView"/>, the <see cref="ComboBox"/> list,
    ///   <see cref="DataGridView"/> and the WinForms-NT modern controls take no space:
    ///   <see cref="SystemInformation.VerticalScrollBarWidth"/> and <see cref="SystemInformation.HorizontalScrollBarHeight"/>
    ///   return 0, so layout code reserves nothing. A thin indicator is drawn over the content while it scrolls (wheel,
    ///   keyboard, code, touch) and when it is first shown or resized, then fades out. It is not hit-testable: clicks
    ///   go to the content. Standalone <see cref="HScrollBar"/> and <see cref="VScrollBar"/> controls stay classic.
    ///  </para>
    ///  <para>Changing the mode lays out and repaints all windows, like a theme change.</para>
    /// </remarks>
    /// <exception cref="ComponentModel.InvalidEnumArgumentException">The value is not a <see cref="Forms.ScrollBarMode"/>.</exception>
    public static ScrollBarMode ScrollBarMode
    {
        get => s_scrollBarMode;
        set
        {
            SourceGenerated.EnumValidator.Validate(value);
            if (s_scrollBarMode == value)
            {
                return;
            }

            bool overlay = NTUsesOverlayScrollBars;
            s_scrollBarMode = value;
            if (overlay != NTUsesOverlayScrollBars)
            {
                NTTheme.OnMetricsChanged();
            }
        }
    }

    /// <summary>Whether scroll bars are overlay indicators (the effective <see cref="ScrollBarMode"/>).</summary>
    internal static bool NTUsesOverlayScrollBars => s_scrollBarMode switch
    {
        ScrollBarMode.Overlay => true,
        ScrollBarMode.Classic => false,
        _ => NTPlatform.IsInitialized && NTPlatform.Current.PrefersOverlayScrollBars,
    };
}
