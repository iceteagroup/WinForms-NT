// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.PropertyGridInternal;

internal partial class PropertyGridView
{
    /// <summary>
    ///  The managed replacement of the WH_MOUSE thread hook of Windows Forms: while <see cref="HookMouseDown"/> is set,
    ///  a mouse press on a control of the application outside <c>control</c> is reported to the client first
    ///  (<see cref="IMouseHookClient.OnClickHooked"/>), which can eat it (for example when the value of the edit box
    ///  is invalid). It is an <see cref="IMessageFilter"/>: WinForms-NT runs the message filters for mouse presses
    ///  before dispatching them.
    /// </summary>
    internal sealed class MouseHook : IMessageFilter
    {
        private readonly PropertyGridView _gridView;
        private readonly Control _control;
        private readonly IMouseHookClient _client;
        private bool _hooked;
        private bool _hookDisable;
        private bool _processing;

        public MouseHook(Control control, IMouseHookClient client, PropertyGridView gridView)
        {
            _control = control;
            _gridView = gridView;
            _client = client;
        }

        public bool DisableMouseHook
        {
            set
            {
                _hookDisable = value;
                if (value)
                {
                    UnhookMouse();
                }
            }
        }

        public bool HookMouseDown
        {
            get => _hooked;
            set
            {
                if (value && !_hookDisable)
                {
                    HookMouse();
                }
                else
                {
                    UnhookMouse();
                }
            }
        }

        public void Dispose() => UnhookMouse();

        private void HookMouse()
        {
            if (!_hooked)
            {
                _hooked = true;
                Application.AddMessageFilter(this);
            }
        }

        private void UnhookMouse()
        {
            if (_hooked)
            {
                _hooked = false;
                Application.RemoveMessageFilter(this);
            }
        }

        bool IMessageFilter.PreFilterMessage(ref Message m)
        {
            switch (m.Msg)
            {
                case Message.WM_LBUTTONDOWN:
                case Message.WM_MBUTTONDOWN:
                case Message.WM_RBUTTONDOWN:
                    return _hooked && Control.FromHandle(m.HWnd) is { } target && ProcessMouseDown(target);
            }

            return false;
        }

        private bool ProcessMouseDown(Control targetControl)
        {
            // If we put up the "invalid" message box, this can be called reentrantly.
            if (_processing)
            {
                return false;
            }

            // If it is us or one of our children just process as normal.
            if (targetControl != _control && !_control.Contains(targetControl))
            {
                // If this a sibling control (e.g. the drop down or buttons), just forward the message and skip the commit.
                bool needCommit = !IsSiblingControl(_control, targetControl);

                try
                {
                    _processing = true;

                    if (needCommit && _client.OnClickHooked())
                    {
                        return true; // There was an error, so eat the mouse.
                    }
                }
                finally
                {
                    _processing = false;
                }

                // Cancel our hook at this point.
                HookMouseDown = false;
            }

            return false;
        }
    }
}
