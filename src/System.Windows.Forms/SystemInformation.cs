// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  Provides information about the current system environment. The metrics are those of Windows 10/11 at 100%
///  scaling (WinForms-NT draws the same visuals everywhere); user settings that differ between systems (double
///  click time, wheel lines...) come from the platform.
/// </summary>
public static class SystemInformation
{
    private static PlatformMetrics Metrics => NTPlatform.Current.Metrics;

    private static IReadOnlyList<PlatformScreen> Screens => NTPlatform.Current.GetScreens();

    private static PlatformScreen PrimaryScreen => Screens.FirstOrDefault(s => s.Primary) ?? Screens[0];

    public static bool DragFullWindows => true;

    public static bool HighContrast => Metrics.HighContrast;

    public static int MouseWheelScrollLines => Metrics.MouseWheelScrollLines;

    public static Size PrimaryMonitorSize => PrimaryScreen.Bounds.Size;

    /// <summary>
    ///  The width of a vertical scroll bar: 17, or 0 with overlay scroll bars (<see cref="Application.ScrollBarMode"/>),
    ///  which take no layout space.
    /// </summary>
    public static int VerticalScrollBarWidth => Application.NTUsesOverlayScrollBars ? 0 : NTClassicScrollBarSize;

    public static int GetVerticalScrollBarWidthForDpi(int dpi) => ScaleHelper.ScaleToDpi(VerticalScrollBarWidth, dpi);

    /// <summary>The height of a horizontal scroll bar: 17, or 0 with overlay scroll bars.</summary>
    public static int HorizontalScrollBarHeight => Application.NTUsesOverlayScrollBars ? 0 : NTClassicScrollBarSize;

    public static int GetHorizontalScrollBarHeightForDpi(int dpi) => ScaleHelper.ScaleToDpi(HorizontalScrollBarHeight, dpi);

    /// <summary>
    ///  The thickness of a classic scroll bar (SM_CXVSCROLL), whatever the scroll bar mode: standalone scroll bar
    ///  controls and the widgets sized like a scroll bar (combo box button, track bar) keep it in overlay mode.
    /// </summary>
    internal const int NTClassicScrollBarSize = 17;

    public static int CaptionHeight => 23;

    public static Size BorderSize => new(1, 1);

    public static Size GetBorderSizeForDpi(int dpi) => new(ScaleHelper.ScaleToDpi(1, dpi), ScaleHelper.ScaleToDpi(1, dpi));

    public static Size FixedFrameBorderSize => new(3, 3);

    public static int VerticalScrollBarThumbHeight => 17;

    public static int HorizontalScrollBarThumbWidth => 17;

    public static Font IconTitleFont => SystemFonts.IconTitleFont!;

    public static Font MenuFont => SystemFonts.MenuFont!;

    public static Font GetMenuFontForDpi(int dpi)
    {
        Font font = MenuFont;
        return dpi == ScaleHelper.OneHundredPercentLogicalDpi ? font : new Font(font.FontFamily, font.SizeInPoints * dpi / 96f, font.Style, GraphicsUnit.Point).CopyTextSettings(font);
    }

    public static Size IconSize => new(32, 32);

    public static Size CursorSize => new(32, 32);

    public static int MenuHeight => 20;

    public static PowerStatus PowerStatus { get; } = new();

    public static Rectangle WorkingArea => PrimaryScreen.WorkingArea;

    public static int KanjiWindowHeight => 0;

    public static bool MousePresent => Metrics.MousePresent;

    public static int VerticalScrollBarArrowHeight => 17;

    public static int VerticalScrollBarArrowHeightForDpi(int dpi) => ScaleHelper.ScaleToDpi(17, dpi);

    public static int HorizontalScrollBarArrowWidth => 17;

    public static int GetHorizontalScrollBarArrowWidthForDpi(int dpi) => ScaleHelper.ScaleToDpi(17, dpi);

    public static bool DebugOS => false;

    public static bool MouseButtonsSwapped => Metrics.SwapMouseButtons;

    public static Size MinimumWindowSize => new(136, 39);

    public static Size CaptionButtonSize => new(36, 22);

    public static Size FrameBorderSize => new(4, 4);

    public static Size MinWindowTrackSize => new(136, 39);

    public static Size DoubleClickSize => Metrics.DoubleClickSize;

    public static int DoubleClickTime => Metrics.DoubleClickTime;

    /// <summary>The time a finger is held still before it is a long press, in milliseconds (docs/TOUCH-GESTURES.md).</summary>
    public static int LongPressTime => NTTouchInput.LongPressMs;

    /// <summary>The distance in logical pixels a finger may move before a touch is a pan rather than a tap.</summary>
    public static int TouchSlop => (int)NTTouchInput.TouchSlop;

    public static Size IconSpacingSize => new(75, 75);

    public static bool RightAlignedMenus => false;

    public static bool PenWindows => false;

    public static bool DbcsEnabled => false;

    public static int MouseButtons => Metrics.MouseButtonsCount;

    public static bool Secure => false;

    public static Size Border3DSize => new(2, 2);

    public static Size MinimizedWindowSpacingSize => new(160, 28);

    public static Size SmallIconSize => new(16, 16);

    public static int ToolWindowCaptionHeight => 23;

    public static Size ToolWindowCaptionButtonSize => new(22, 22);

    public static Size MenuButtonSize => new(19, 19);

    public static ArrangeStartingPosition ArrangeStartingPosition => ArrangeStartingPosition.BottomLeft;

    public static ArrangeDirection ArrangeDirection => ArrangeDirection.Left;

    public static Size MinimizedWindowSize => new(160, 28);

    public static Size MaxWindowTrackSize
    {
        get
        {
            // WINFORMS_NT_UNCONSTRAINED=1: a form may be larger than the desktop (screenshots of a fixed size on a
            // machine with a small screen, docs/NORTHWIND-SHOTS.md); the part outside the screen is not visible.
            if (NTUnconstrainedWindows)
            {
                return new Size(short.MaxValue, short.MaxValue);
            }

            Rectangle virtualScreen = VirtualScreen;
            return new Size(virtualScreen.Width + 12, virtualScreen.Height + 12);
        }
    }

    /// <summary>
    ///  The environment variable <c>WINFORMS_NT_UNCONSTRAINED=1</c> (read each time, so that an application can set it
    ///  for itself before it sizes its forms): the size of a form is not limited to the desktop.
    /// </summary>
    internal static bool NTUnconstrainedWindows => Environment.GetEnvironmentVariable("WINFORMS_NT_UNCONSTRAINED") is "1" or "true";

    public static Size PrimaryMonitorMaximizedWindowSize
    {
        get
        {
            Rectangle area = PrimaryScreen.WorkingArea;
            return new Size(area.Width + 16, area.Height + 16);
        }
    }

    public static bool Network => true;

    public static bool TerminalServerSession => false;

    public static BootMode BootMode => BootMode.Normal;

    public static Size DragSize => Metrics.DragSize;

    public static bool ShowSounds => false;

    public static Size MenuCheckSize => new(15, 15);

    public static bool MidEastEnabled => false;

    public static bool NativeMouseWheelSupport => true;

    public static bool MouseWheelPresent => Metrics.MouseWheelPresent;

    public static Rectangle VirtualScreen
    {
        get
        {
            Rectangle bounds = Rectangle.Empty;
            foreach (PlatformScreen screen in Screens)
            {
                bounds = bounds.IsEmpty ? screen.Bounds : Rectangle.Union(bounds, screen.Bounds);
            }

            return bounds;
        }
    }

    public static int MonitorCount => Screens.Count;

    public static bool MonitorsSameDisplayFormat => Screens.Select(s => s.BitsPerPixel).Distinct().Count() <= 1;

    public static string ComputerName => Metrics.ComputerName;

    public static string UserDomainName => Metrics.UserDomainName;

    public static bool UserInteractive => Environment.UserInteractive;

    public static string UserName => Metrics.UserName;

    public static bool IsDropShadowEnabled => true;

    public static bool IsFlatMenuEnabled => true;

    public static bool IsFontSmoothingEnabled => true;

    public static int FontSmoothingContrast => 1200;

    public static int FontSmoothingType => 2;

    public static int IconHorizontalSpacing => 75;

    public static int IconVerticalSpacing => 75;

    public static bool IsIconTitleWrappingEnabled => true;

    public static bool MenuAccessKeysUnderlined => false;

    public static int KeyboardDelay => Metrics.KeyboardDelay;

    public static bool IsKeyboardPreferred => false;

    public static int KeyboardSpeed => Metrics.KeyboardSpeed;

    public static Size MouseHoverSize => Metrics.MouseHoverSize;

    public static int MouseHoverTime => Metrics.MouseHoverTime;

    public static int MouseSpeed => 10;

    public static bool IsSnapToDefaultEnabled => false;

    public static LeftRightAlignment PopupMenuAlignment => LeftRightAlignment.Left;

    public static bool IsMenuFadeEnabled => true;

    public static int MenuShowDelay => 400;

    public static bool IsComboBoxAnimationEnabled => true;

    public static bool IsTitleBarGradientEnabled => true;

    public static bool IsHotTrackingEnabled => true;

    public static bool IsListBoxSmoothScrollingEnabled => true;

    public static bool IsMenuAnimationEnabled => true;

    public static bool IsSelectionFadeEnabled => true;

    public static bool IsToolTipAnimationEnabled => true;

    public static bool UIEffectsEnabled => true;

    public static bool IsActiveWindowTrackingEnabled => false;

    public static int ActiveWindowTrackingDelay => 0;

    public static bool IsMinimizeRestoreAnimationEnabled => true;

    public static int BorderMultiplierFactor => 1;

    public static int CaretBlinkTime => Metrics.CaretBlinkTime;

    public static int CaretWidth => Metrics.CaretWidth;

    public static int MouseWheelScrollDelta => 120;

    public static int VerticalFocusThickness => 1;

    public static int HorizontalFocusThickness => 1;

    public static int VerticalResizeBorderThickness => 4;

    public static int HorizontalResizeBorderThickness => 4;

    public static ScreenOrientation ScreenOrientation
    {
        get
        {
            Size size = PrimaryScreen.Bounds.Size;
            return size.Width >= size.Height ? ScreenOrientation.Angle0 : ScreenOrientation.Angle90;
        }
    }

    public static int SizingBorderWidth => 1;

    public static Size SmallCaptionButtonSize => new(22, 22);

    public static Size MenuBarButtonSize => new(19, 19);

    internal static bool InLockedTerminalSession() => false;
}
