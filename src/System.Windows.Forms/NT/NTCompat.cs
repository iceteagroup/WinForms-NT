// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Reflection;

namespace System.Windows.Forms
{
    /// <summary>
    ///  Replaces the WinForms source-generated enum validators: throws <see cref="InvalidEnumArgumentException"/>
    ///  for values that are not defined (or, for [Flags] enums, not a combination of defined flags).
    /// </summary>
    internal static class SourceGenerated
    {
        internal static class EnumValidator
        {
            public static void Validate<T>(T value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
                where T : struct, Enum
            {
                if (!IsValid(value))
                {
                    throw new InvalidEnumArgumentException(paramName, Convert.ToInt32(value), typeof(T));
                }
            }

            private static bool IsValid<T>(T value) where T : struct, Enum
            {
                if (Enum.IsDefined(value))
                {
                    return true;
                }

                if (typeof(T).GetCustomAttribute<FlagsAttribute>() is null)
                {
                    return false;
                }

                ulong all = 0;
                foreach (T defined in Enum.GetValues<T>())
                {
                    all |= Convert.ToUInt64(defined);
                }

                return (Convert.ToUInt64(value) & ~all) == 0;
            }
        }
    }

    /// <summary>
    ///  DPI scaling helpers (the Windows version reads the DPI of monitors and windows). WinForms-NT works in logical
    ///  pixels at 96 DPI; the platform scales the surfaces for high density displays.
    /// </summary>
    internal static class ScaleHelper
    {
        internal const int OneHundredPercentLogicalDpi = 96;

        internal static int InitialSystemDpi => OneHundredPercentLogicalDpi;

        internal static bool IsThreadPerMonitorV2Aware => true;

        internal static bool IsScalingRequired => false;

        internal static bool IsScalingRequirementMet => true;

        internal static int ScaleToDpi(int value, int dpi) => (int)Math.Round(value * (dpi / (double)OneHundredPercentLogicalDpi));

        internal static Size ScaleToDpi(Size size, int dpi) => new(ScaleToDpi(size.Width, dpi), ScaleToDpi(size.Height, dpi));

        internal static int ScaleToInitialSystemDpi(int value) => value;

        internal static Size ScaleToInitialSystemDpi(Size size) => size;

        internal static Padding ScaleToDpi(Padding padding, int dpi) => new(
            ScaleToDpi(padding.Left, dpi),
            ScaleToDpi(padding.Top, dpi),
            ScaleToDpi(padding.Right, dpi),
            ScaleToDpi(padding.Bottom, dpi));
    }

    /// <summary>The Windows version checks of Windows Forms: WinForms-NT always behaves like current Windows 11.</summary>
    internal static class OsVersion
    {
        public static bool IsWindows10_1507OrGreater() => true;

        public static bool IsWindows10_1607OrGreater() => true;

        public static bool IsWindows10_1703OrGreater() => true;

        public static bool IsWindows10_1709OrGreater() => true;

        public static bool IsWindows10_18030rGreater() => true;

        public static bool IsWindows11_OrGreater() => true;

        public static bool IsWindows11_22H2OrGreater() => true;

        public static bool IsWindows8_1OrGreater() => true;

        public static bool IsWindows8OrGreater() => true;
    }

    // Native window plumbing of Control with no equivalent in WinForms-NT.
    public partial class Control
    {
        /// <summary>Text of the control (GetWindowText/SetWindowText of the native window).</summary>
        internal virtual string WindowText
        {
            get => _text ?? string.Empty;
            set => _text = value;
        }

        /// <summary>Uses the thread id of the UI thread (there are no window threads).</summary>
        internal uint CreateThreadId => (uint)(NTDispatcher.UIThread ?? Thread.CurrentThread).ManagedThreadId;

        // No font handles: controls paint with the managed Font directly.
        private static void DisposeFontHandle()
        {
        }

        private static void SetWindowFont()
        {
        }

        // No window styles.
        private protected void SetWindowStyle(int flag, bool value)
        {
        }

        // Drop targets are found by NTDragDrop from AllowDrop.
        private static void SetAcceptDrops(bool accept)
        {
        }

        // Mouse leave/hover tracking is done by NTTopLevelWindow.
        private static void UnhookMouseEvent()
        {
        }

        private void RefreshVisualStylesModeNonClientArea()
        {
            // The non-client area (WM_NCCALCSIZE) may have another size in the new mode.
            NTUpdateNonClient();
            NTInvalidateNonClient();
        }

        /// <summary>Raises SystemColorsChanged on the control and its children (WM_SYSCOLORCHANGE broadcast).</summary>
        internal void NTOnSystemColorsChanged()
        {
            OnSystemColorsChanged(EventArgs.Empty);
        }
    }
}

namespace System.Windows.Forms.Primitives
{
    internal static partial class LocalAppContextSwitches
    {
    }
}

namespace System.Windows.Forms
{
    /// <summary>
    ///  The keys a control wants to receive instead of the dialog navigation (the WM_GETDLGCODE answer of native
    ///  controls). Controls that replace native ones override <see cref="Control.NTDialogCode"/>.
    /// </summary>
    [Flags]
    internal enum NTDialogCodes
    {
        None = 0,
        WantArrows = 0x1,
        WantTab = 0x2,
        WantAllKeys = 0x4,
        WantChars = 0x80,
    }

    public partial class Control
    {
        internal virtual NTDialogCodes NTDialogCode => NTDialogCodes.None;

        /// <summary>The control becoming active (ThreadContext.ActivatingControl).</summary>
        internal static Control? NTActivatingControl { get; set; }

        /// <summary>Shows the control's cursor again if the mouse is over it (WM_SETCURSOR).</summary>
        internal void NTRefreshCursor()
        {
            if (NTTopLevel is { } window && (Capture || ClientRectangle.Contains(PointToClient(MousePosition))))
            {
                window.SetCursor(Application.UseWaitCursor || UseWaitCursor ? Cursors.WaitCursor : Cursor);
            }
        }
    }
}
