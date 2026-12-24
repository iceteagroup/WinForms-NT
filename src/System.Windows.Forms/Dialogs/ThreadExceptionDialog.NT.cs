// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms;

public partial class ThreadExceptionDialog
{
    /// <summary>
    ///  Whether an unhandled UI exception shows the dialog (Application.ThreadContext.OnThreadException). Off on the
    ///  headless platform unless a test turns it on, so that unattended runs never block on a modal dialog.
    /// </summary>
    internal static bool? NTShowOnUnhandledException { get; set; }

    /// <summary>Whether the default handling of an unhandled UI exception shows the dialog.</summary>
    internal static bool NTShouldShowDefault
        => NTShowOnUnhandledException
            ?? (SystemInformation.UserInteractive && NTPlatform.IsInitialized && NTPlatform.Current is not HeadlessPlatform);

    /// <summary>The "down" and "up" symbols of the details button (ScaleHelper.GetSmallIconResourceAsBitmap).</summary>
    private static Bitmap NTGetSmallIcon(Type type, string name, int dpi)
    {
        _ = type;
        int size = ScaleHelper.ScaleToDpi(16, dpi);
        return NTStockGlyphs.CreateImage(name == DownBitmapName ? NTStockGlyph.Expand : NTStockGlyph.Collapse, new Size(size, size));
    }

    /// <summary>On a screen narrower than the dialog (a phone), the dialog shrinks: the texts narrow, the buttons move.</summary>
    private void NTFitScreen()
    {
        Rectangle workingArea = NTDialogs.GetWorkingArea(ActiveForm);
        int available = workingArea.Width - 2 * LogicalToDeviceUnits(NTDialogs.CompactMargin);
        int delta = available - Width;
        if (delta >= 0)
        {
            return;
        }

        int clientWidth = ClientSize.Width + delta;
        foreach (Control control in Controls)
        {
            if (control is Label or TextBox)
            {
                control.Width = Math.Max(LogicalToDeviceUnits(40), control.Width + delta);
            }
        }

        // The buttons share the width.
        Button[] buttons = [.. Controls.OfType<Button>().OrderBy(b => b.Left)];
        int margin = LogicalToDeviceUnits(8);
        int width = (clientWidth - margin * (buttons.Length + 1)) / Math.Max(1, buttons.Length);
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i].SetBounds(margin + i * (width + margin), buttons[i].Top, width, buttons[i].Height);
        }

        // The message wraps on more lines.
        Size text = TextRenderer.MeasureText(_message.Text, Font, new Size(_message.Width, int.MaxValue), TextFormatFlags.WordBreak);
        int grow = Math.Max(0, text.Height - _message.Height);
        _message.Height += grow;
        foreach (Control control in Controls)
        {
            if (control != _message && control != _pictureBox && control.Top >= _message.Top)
            {
                control.Top += grow;
            }
        }

        ClientSize = new Size(clientWidth, ClientSize.Height + grow);
        StartPosition = FormStartPosition.Manual;
        Location = new Point(workingArea.X + (workingArea.Width - Width) / 2, workingArea.Y + Math.Max(0, (workingArea.Height - Height) / 3));
    }

    /// <summary>The details text box (tests).</summary>
    internal TextBox NTDetails => _details;

    internal Button NTDetailsButton => _detailsButton;

    internal Button NTContinueButton => _continueButton;

    internal Button NTQuitButton => _quitButton;

    /// <summary>
    ///  The default handling of an unhandled exception in the UI thread when no ThreadException handler is attached:
    ///  the dialog, then Quit exits the application and Help shows the help of a <see cref="WarningException"/>.
    /// </summary>
    /// <summary>
    ///  Ends the process after Quit (Environment.Exit, as in Windows Forms). Tests replace it: a Quit pressed in a test
    ///  must fail that test, not end the test host.
    /// </summary>
    internal static Action<Exception> NTExitProcess { get; set; } = static _ => Environment.Exit(0);

    internal static void NTShowDefault(Exception exception)
    {
        if (!NTShouldShowDefault)
        {
            return;
        }

        // Where the platform cannot block, the dialog is shown without a nested loop and the code that raised the
        // exception goes on at once (as after Continue); Quit still exits the application.
        ThreadExceptionDialog dialog = new(exception);
        dialog.NTShowDialogOrBegin(null, result =>
        {
            dialog.Dispose();
            switch (result)
            {
                case DialogResult.Abort:
                    Application.Exit();
                    NTExitProcess(exception);
                    break;
                case DialogResult.Yes:
                    if (exception is WarningException warning)
                    {
                        Help.ShowHelp(null, warning.HelpUrl, warning.HelpTopic);
                    }

                    break;
            }
        });
    }
}

public sealed partial class Application
{
    /// <summary>Whether the application attached a <see cref="ThreadException"/> handler.</summary>
    internal static bool CustomThreadExceptionHandlerAttached => s_threadExceptionHandler is not null;
}
