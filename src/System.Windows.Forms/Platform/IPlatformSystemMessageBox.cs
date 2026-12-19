// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform;

/// <summary>
///  What <see cref="MessageBox"/> asks the system's own message box: the text, the caption, the buttons (their localized
///  labels, without the mnemonic ampersand, in the order Windows shows them, and the result of each), the default
///  button, the result of Escape (null: the box must be answered) and the icon. <paramref name="Style"/> is the MB_
///  style Windows takes (buttons, icon, default button and options of <see cref="MessageBox.Show(string)"/>).
/// </summary>
internal sealed record PlatformMessageBoxRequest(
    string Text,
    string Caption,
    MessageBoxIcon Icon,
    IReadOnlyList<(string Label, DialogResult Result)> Buttons,
    int DefaultIndex,
    DialogResult? EscapeResult,
    bool RightToLeft,
    uint Style);

/// <summary>
///  A platform or a window that shows the system's own message box (Windows: user32's <c>MessageBox</c>; macOS:
///  <c>NSAlert</c>; Android: <c>AlertDialog</c>; iOS: <c>UIAlertController</c>), used when <see cref="NativeUI.Dialogs"/>
///  is <see cref="NativeUIMode.Native"/>.
/// </summary>
internal interface IPlatformSystemMessageBox
{
    /// <summary>
    ///  Shows the message box, owned by <paramref name="owner"/> when there is one. Completes on the UI thread with the
    ///  button chosen, or with null when the system's box could not be shown (WinForms-NT's is shown instead).
    /// </summary>
    Task<DialogResult?> ShowMessageBoxAsync(IPlatformWindow? owner, PlatformMessageBoxRequest request);
}
