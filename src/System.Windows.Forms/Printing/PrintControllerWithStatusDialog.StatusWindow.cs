// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms;

public partial class PrintControllerWithStatusDialog
{
    /// <summary>The status dialog being shown (tests).</summary>
    internal static Form? NTStatusDialog { get; private set; }

    /// <summary>
    ///  WinForms-NT: the status dialog. Windows Forms runs it on a background thread with its own message loop while the
    ///  document prints on the calling thread; WinForms-NT has one UI thread, so the dialog is shown on it, the other
    ///  windows are blocked like during a modal dialog, and the dispatcher runs once per page (painting the dialog and
    ///  delivering a click on Cancel).
    /// </summary>
    private sealed class StatusWindow
    {
        internal bool _canceled;
        private readonly PrintControllerWithStatusDialog _parent;
        private readonly List<NTTopLevelWindow> _blocked = [];
        private StatusDialog? _dialog;

        internal StatusWindow(PrintControllerWithStatusDialog parent)
        {
            _parent = parent;
            if (!NTDispatcher.IsUIThread)
            {
                return;
            }

            Form? owner = Form.ActiveForm;
            _dialog = new StatusDialog(this, parent._dialogTitle)
            {
                StartPosition = owner is null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent,
                ShowInTaskbar = false,
            };

            if (owner is not null && !owner.IsDisposed)
            {
                _dialog.Owner = owner;
                _dialog.StartPosition = FormStartPosition.Manual;
                _dialog.Location = new Drawing.Point(
                    owner.Left + (owner.Width - _dialog.Width) / 2,
                    owner.Top + (owner.Height - _dialog.Height) / 2);
            }

            UpdateLabel();
            _dialog.Show();
            foreach (NTTopLevelWindow window in NTWindowManager.Windows)
            {
                if (window.Root != _dialog && !window.ModalBlocked)
                {
                    window.ModalBlocked = true;
                    _blocked.Add(window);
                }
            }

            NTStatusDialog = _dialog;
            Pump();
        }

        internal void Stop()
        {
            foreach (NTTopLevelWindow window in _blocked)
            {
                window.ModalBlocked = false;
            }

            _blocked.Clear();
            if (_dialog is { } dialog)
            {
                _dialog = null;
                if (NTStatusDialog == dialog)
                {
                    NTStatusDialog = null;
                }

                Form? owner = dialog.Owner;
                dialog.Close();
                dialog.Dispose();
                if (owner is { IsDisposed: false, Visible: true })
                {
                    owner.Activate();
                }
            }
        }

        internal void UpdateLabel()
        {
            if (_dialog is { } dialog)
            {
                // "page {0} of {1}"
                dialog._messageLabel.Text = string.Format(
                    SR.PrintControllerWithStatusDialog_NowPrinting,
                    _parent._pageNumber,
                    _parent._document?.DocumentName);
                Pump();
            }
        }

        /// <summary>Paints the dialog and delivers the pending input (a click on Cancel).</summary>
        private static void Pump()
        {
            // The headless platform delivers nothing by itself: the tests drive the dialog.
            if (NTPlatform.IsInitialized && NTPlatform.Current is HeadlessPlatform)
            {
                return;
            }

            Application.NTDoEvents();
        }
    }
}
