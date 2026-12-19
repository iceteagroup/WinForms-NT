// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

// Core hooks used by the text editing controls (TextBoxBase family).
public partial class Control
{
    /// <summary>
    ///  Paints the client area of a control that replaces a native one and does not use
    ///  <see cref="ControlStyles.UserPaint"/> (the native control painted itself on WM_ERASEBKGND/WM_PAINT, so
    ///  neither OnPaintBackground nor OnPaint ran). Returns <see langword="true"/> when the control painted itself.
    /// </summary>
    internal virtual bool NTPaintNativeClient(PaintEventArgs e) => false;

    /// <summary>
    ///  Called when <see cref="CanEnableIme"/> may have changed (password or read-only mode). On Windows this
    ///  associated or removed the IME context; the platforms have no per-control IME switch, so text controls ignore
    ///  composition themselves when <see cref="CanEnableIme"/> is false.
    /// </summary>
    internal void VerifyImeRestrictedModeChanged()
    {
        if (Focused && !CanEnableIme)
        {
            // Ends a composition in progress.
            NTOnTextComposition(string.Empty, 0, 0);
        }
    }

    /// <summary>
    ///  ImmNotifyIME(NI_COMPOSITIONSTR, CPS_COMPLETE): asks the platform input method to commit its composition (the
    ///  composed text arrives as text input). See <see cref="Platform.IPlatformWindow.CompleteComposition"/>.
    /// </summary>
    internal void NTCompleteComposition() => NTTopLevel?.Window.CompleteComposition();

    /// <summary>Whether the current input language is Korean (ImeModeConversion.KoreanTable upstream).</summary>
    internal static bool NTIsKoreanInputLanguage
        => ((int)InputLanguage.CurrentInputLanguage.Handle & 0x3FF) == 0x12;

    /// <summary>
    ///  A key goes down in this control, before any processing (shortcuts, dialog keys, KeyDown), as a window subclass
    ///  sees it first (the shell AutoComplete object of the edit controls).
    /// </summary>
    internal virtual void NTObserveKeyDown(Keys keyData)
    {
    }
}
