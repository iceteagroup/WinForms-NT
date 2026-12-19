// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// The native parts of Help: ShellExecute (HTML files and URLs) and the HtmlHelp text popup (HH_DISPLAY_TEXT_POPUP).
// Compiled HTML Help (.chm/.col) needs the Windows HTML Help engine and is not supported.
public static partial class Help
{
    private const int PopupMaxTextWidth = 360;
    private const int PopupMargin = 8;

    private static NTHelpPopup? s_popup;

    /// <summary>
    ///  Replaces the shell when opening a help URL (tests, or applications that show help in their own viewer).
    ///  Receives the resolved URI string; when <see langword="null"/>, the URI is opened with the shell.
    /// </summary>
    internal static Action<string>? NTOpenOverride { get; set; }

    /// <summary>Raised when compiled HTML Help (.chm/.col), which is not supported, was requested.</summary>
    internal static event Action<Control?, string?, HelpNavigator, object?>? NTUnsupportedHelpRequested;

    /// <summary>The text popup shown by <see cref="ShowPopup"/>, while it is open.</summary>
    internal static Control? NTCurrentPopup => s_popup is { IsDisposed: false, Visible: true } ? s_popup : null;

    /// <summary>ShellExecute: opens the file or URL with the application the desktop associates with it.</summary>
    private static void NTOpen(Uri uri)
    {
        string target = uri.IsFile ? uri.LocalPath + uri.Fragment : uri.ToString();
        if (NTOpenOverride is { } open)
        {
            open(target);
            return;
        }

        if (NTPlatform.IsInitialized && NTPlatform.Current.OpenUri(target))
        {
            return;
        }

        try
        {
            using Process? process = Process.Start(new ProcessStartInfo(uri.IsFile && uri.Fragment.Length == 0 ? uri.LocalPath : uri.ToString())
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            // ShellExecute failed silently too.
        }
    }

    /// <summary>
    ///  HH_DISPLAY_TEXT_POPUP: a bordered window with the text, whose top center is at <paramref name="location"/>
    ///  (screen coordinates). It closes on a click or a key press.
    /// </summary>
    private static void NTShowTextPopup(Control? parent, string caption, Point location)
    {
        NTDispatcher.EnsureUIThread();
        if (s_popup is null || s_popup.IsDisposed)
        {
            s_popup = new NTHelpPopup();
        }

        NTHelpPopup popup = s_popup;
        popup.Text = caption ?? string.Empty;
        Size size = popup.Measure();
        Rectangle bounds = NTPopupManager.FitToScreen(new Rectangle(location.X - size.Width / 2, location.Y, size.Width, size.Height));

        Control? owner = parent?.TopLevelControlInternal ?? parent ?? Form.ActiveForm;
        NTPopupOptions options = new() { Kind = PlatformWindowKind.Popup, TakesKeyboard = true };
        popup.NTShowPopup(owner, bounds, options);

        popup.Invalidate();
    }

    /// <summary>The text popup window.</summary>
    private sealed class NTHelpPopup : Control
    {
        private const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        internal NTHelpPopup()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, false);
            Visible = false;
            Font = SystemFonts.StatusFont ?? DefaultFont;
            BackColor = SystemColors.Window;
            ForeColor = SystemColors.WindowText;
        }

        internal override bool NTCanActivate => false;

        internal Size Measure()
        {
            Size text = TextRenderer.MeasureText(Text, Font, new Size(PopupMaxTextWidth, int.MaxValue), Flags);
            return new Size(text.Width + 2 * PopupMargin + 2, text.Height + 2 * PopupMargin + 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle bounds = ClientRectangle;
            g.FillRectangle(NTThemeBrushes.Brush(BackColor), bounds);
            g.DrawRectangle(NTThemeBrushes.Pen(SystemColors.WindowFrame), 0, 0, bounds.Width - 1, bounds.Height - 1);
            Rectangle text = Rectangle.Inflate(bounds, -PopupMargin - 1, -PopupMargin - 1);
            TextRenderer.DrawText(g, Text, Font, text, ForeColor, Flags);
        }

        protected override void OnPaintBackground(PaintEventArgs pevent)
        {
        }

        internal override void NTOnMouseDown(Point location, MouseButtons button, int clicks) => NTHidePopup();

        internal override void NTDefaultKeyDown(KeyEventArgs e) => NTHidePopup();

        protected override bool ProcessDialogKey(Keys keyData)
        {
            NTHidePopup();
            return true;
        }
    }
}
