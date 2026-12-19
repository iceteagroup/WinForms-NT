// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

public static partial class ToolStripManager
{
    /// <remarks>
    ///  <para>
    ///   The menu mode. Upstream this was a message filter (plus a message hook) that ate mouse moves, dismissed
    ///   the menus on clicks outside and on activation changes, and redirected the keyboard messages to the active
    ///   toolstrip. WinForms-NT (no window messages, no hooks) splits it:
    ///  </para>
    ///  <list type="bullet">
    ///   <item><description>
    ///    the dropdowns are popups (<see cref="Control.NTShowPopup"/>): the popup manager closes them on clicks
    ///    outside and when the application is deactivated, and gives them the keyboard;
    ///   </description></item>
    ///   <item><description>
    ///    this filter still redirects the keyboard messages to the active toolstrip (a menu strip activated with
    ///    Alt or F10 does not take the focus), and it exits the menu mode when the mouse is pressed outside the
    ///    active (non dropdown) toolstrip or when the active window changes.
    ///   </description></item>
    ///  </list>
    /// </remarks>
    internal partial class ModalMenuFilter : IMessageModifyAndFilter
    {
        // The window that was active when we showed the dropdown (upstream: an HWND).
        private Control? _activeWindow;
        // The window that was last known to be active
        private Control? _lastActiveWindow;
        private List<ToolStrip>? _inputFilterQueue;
        private bool _inMenuMode;
        private bool _showUnderlines;
        private bool _menuKeyToggle;
        private bool _suspendMenuMode;
        private Timer? _ensureMessageProcessingTimer;
        private const int MessageProcessingInterval = 500;

        private ToolStrip? _toplevelToolStrip;

        private readonly WeakReference<IKeyboardToolTip?> _lastFocusedTool = new(null);

        [ThreadStatic]
        private static ModalMenuFilter? t_instance;

        internal static ModalMenuFilter Instance => t_instance ??= new ModalMenuFilter();

        private ModalMenuFilter()
        {
        }

        /// <summary>
        ///  The root control of the window that was active when we popped the first dropdown.
        /// </summary>
        internal static Control? ActiveWindow => Instance._activeWindow;

        // returns whether or not we should show focus cues for mnemonics.
        public bool ShowUnderlines
        {
            get => _showUnderlines;
            set
            {
                if (_showUnderlines != value)
                {
                    _showUnderlines = value;
                    NotifyMenuModeChange(invalidateText: true, activationChange: false);
                }
            }
        }

        /// <summary>
        ///  Returns whether or not someone has called EnterMenuMode.
        /// </summary>
        internal static bool InMenuMode => Instance._inMenuMode;

        internal static bool MenuKeyToggle
        {
            get => Instance._menuKeyToggle;
            set => Instance._menuKeyToggle = value;
        }

        private static Control? GetActiveWindowRoot()
        {
            NTTopLevelWindow? window = NTWindowManager.ActiveWindow;
            return window is null || window.IsDisposed ? null : window.Root;
        }

        // ToolStrip analog to WM_ENTERMENULOOP
        private void EnterMenuModeCore()
        {
            Debug.Assert(!InMenuMode, "How did we get here if we're already in menu mode?");

            if (!InMenuMode)
            {
                _activeWindow = GetActiveWindowRoot();
                _lastActiveWindow = _activeWindow;

                Application.AddMessageFilter(this);
                NTWindowManager.MouseDownAnywhere += OnMouseDownAnywhere;

                _inMenuMode = true;

                NotifyLastLastFocusedToolAboutFocusLoss();

                // Check the activation regularly.
                ProcessMessages(true);
            }
        }

        internal void NotifyLastLastFocusedToolAboutFocusLoss()
        {
            IKeyboardToolTip? lastFocusedTool = KeyboardToolTipStateMachine.Instance.LastFocusedTool;
            if (lastFocusedTool is not null)
            {
                _lastFocusedTool.SetTarget(lastFocusedTool);
                KeyboardToolTipStateMachine.Instance.NotifyAboutLostFocus(lastFocusedTool);
            }
        }

        internal static void ExitMenuMode() => Instance.ExitMenuModeCore();

        private void ExitMenuModeCore()
        {
            // Ensure we've cleaned up the timer.
            ProcessMessages(process: false);

            if (!InMenuMode)
            {
                return;
            }

            try
            {
                Application.RemoveMessageFilter(this);
                NTWindowManager.MouseDownAnywhere -= OnMouseDownAnywhere;

                _activeWindow = null;
                _lastActiveWindow = null;
                _inputFilterQueue?.Clear();

                if (_lastFocusedTool.TryGetTarget(out IKeyboardToolTip? tool) && tool is not null)
                {
                    KeyboardToolTipStateMachine.Instance.NotifyAboutGotFocus(tool);
                }
            }
            finally
            {
                _inMenuMode = false;

                // Skip the setter here so we only iterate through the toolstrips once.
                bool textStyleChanged = _showUnderlines;
                _showUnderlines = false;
                NotifyMenuModeChange(invalidateText: textStyleChanged, activationChange: true);
            }
        }

        internal static ToolStrip? GetActiveToolStrip() => Instance.GetActiveToolStripInternal();

        internal ToolStrip? GetActiveToolStripInternal()
        {
            if (_inputFilterQueue is not null && _inputFilterQueue.Count > 0)
            {
                return _inputFilterQueue[^1];
            }

            return null;
        }

        /// <summary>
        ///  Returns the ToolStrip that is at the root.
        /// </summary>
        private ToolStrip? GetCurrentTopLevelToolStrip()
        {
            if (_toplevelToolStrip is null)
            {
                ToolStrip? activeToolStrip = GetActiveToolStripInternal();
                if (activeToolStrip is not null)
                {
                    _toplevelToolStrip = activeToolStrip.GetToplevelOwnerToolStrip();
                }
            }

            return _toplevelToolStrip;
        }

        internal static void ProcessMenuKeyDown(ref Message m)
        {
            Keys keyData = (Keys)(nint)m.WParam;

            if (Control.FromHandle(m.HWnd) is ToolStrip toolStrip && !toolStrip.IsDropDown)
            {
                return;
            }

            // Handle the case where the ALT key has been pressed down while a dropdown was open. We need to clear
            // off the MenuKeyToggle so the next ALT will activate the menu.
            if (IsMenuKey(keyData))
            {
                if (!InMenuMode && MenuKeyToggle)
                {
                    MenuKeyToggle = false;
                }
                else if (!MenuKeyToggle)
                {
                    Instance.ShowUnderlines = true;
                }
            }
        }

        internal static void CloseActiveDropDown(ToolStripDropDown activeToolStripDropDown, ToolStripDropDownCloseReason reason)
        {
            activeToolStripDropDown.SetCloseReason(reason);
            activeToolStripDropDown.Visible = false;

            // There's no more dropdowns left in the chain
            if (GetActiveToolStrip() is null)
            {
                ExitMenuMode();

                // Make sure we roll selection off  the toplevel toolstrip.
                activeToolStripDropDown.OwnerItem?.Unselect();
            }
        }

        /// <summary>
        ///  Checks the activation every 500ms (upstream: a timer that kept messages flowing through the filter).
        /// </summary>
        private void ProcessMessages(bool process)
        {
            if (process)
            {
                if (_ensureMessageProcessingTimer is null)
                {
                    _ensureMessageProcessingTimer = new Timer();
                    _ensureMessageProcessingTimer.Tick += (_, _) => CheckActivation();
                }

                _ensureMessageProcessingTimer.Interval = MessageProcessingInterval;
                _ensureMessageProcessingTimer.Enabled = true;
            }
            else if (_ensureMessageProcessingTimer is not null)
            {
                _ensureMessageProcessingTimer.Enabled = false;
                _ensureMessageProcessingTimer.Dispose();
                _ensureMessageProcessingTimer = null;
            }
        }

        /// <summary>
        ///  A mouse button was pressed in a window of the application (after the popup manager closed the dropdowns
        ///  the press is outside of): exits the menu mode when the press is outside the active toolstrip.
        /// </summary>
        private void OnMouseDownAnywhere(NTTopLevelWindow window, Point surfaceLocation)
        {
            if (_suspendMenuMode || window.IsDisposed)
            {
                return;
            }

            Point screen = window.Window.Bounds.Location;
            screen.Offset(surfaceLocation);
            ProcessMouseButtonPressed(window.Root, screen);
        }

        private void ProcessMouseButtonPressed(Control windowRoot, Point screenLocation)
        {
            int countDropDowns = _inputFilterQueue?.Count ?? 0;
            for (int i = 0; i < countDropDowns; i++)
            {
                ToolStrip? activeToolStrip = GetActiveToolStripInternal();

                if (activeToolStrip is not null && !activeToolStrip.IsDisposed)
                {
                    Point translatedLocation = activeToolStrip.PointToClient(screenLocation);
                    if (!activeToolStrip.ClientRectangle.Contains(translatedLocation) || !activeToolStrip.Visible)
                    {
                        if (activeToolStrip is ToolStripDropDown activeToolStripDropDown)
                        {
                            // Normally closed by the popup manager (it is an auto closing popup): only dropdowns
                            // that are not popups get here.
                            if (!(activeToolStripDropDown.OwnerToolStrip is { } ownerToolStrip
                                && activeToolStripDropDown.OwnerDropDownItem is { } ownerItem
                                && ownerToolStrip.RectangleToScreen(ownerItem.DropDownButtonArea).Contains(screenLocation)))
                            {
                                // The owner item should handle closing the dropdown
                                // this allows code such as if (DropDown.Visible) { Hide, Show } etc.
                                CloseActiveDropDown(activeToolStripDropDown, ToolStripDropDownCloseReason.AppClicked);
                            }
                            else
                            {
                                break;
                            }
                        }
                        else
                        {
                            // Make sure we clear the selection.
                            activeToolStrip.NotifySelectionChange(item: null);

                            // We're a toplevel toolstrip and we've clicked somewhere else. Exit menu mode.
                            ExitMenuModeCore();
                        }
                    }
                    else
                    {
                        // We've found a dropdown that intersects with the mouse message
                        break;
                    }
                }
                else
                {
                    if (activeToolStrip is not null)
                    {
                        RemoveActiveToolStripCore(activeToolStrip);
                    }

                    break;
                }
            }
        }

        private bool ProcessActivationChange()
        {
            int countDropDowns = _inputFilterQueue?.Count ?? 0;
            for (int i = 0; i < countDropDowns; i++)
            {
                if (GetActiveToolStripInternal() is ToolStripDropDown activeDropDown && activeDropDown.AutoClose)
                {
                    activeDropDown.Visible = false;
                }
            }

            ExitMenuModeCore();
            return true;
        }

        /// <summary>Exits the menu mode when another window (that is not a dropdown) became active.</summary>
        private void CheckActivation()
        {
            if (!InMenuMode || _suspendMenuMode)
            {
                return;
            }

            ToolStrip? activeToolStrip = GetActiveToolStrip();
            if (activeToolStrip is null)
            {
                return;
            }

            Control? activeWindow = GetActiveWindowRoot();
            if (activeWindow != _lastActiveWindow)
            {
                if (activeWindow is null)
                {
                    // The application lost the activation.
                    ProcessActivationChange();
                }
                else if (activeWindow is not ToolStripDropDown
                    && activeWindow != activeToolStrip.TopLevelControlInternal
                    && activeWindow != _activeWindow)
                {
                    // Not a dropdown, and not the window of the active toolstrip or the active window.
                    ProcessActivationChange();
                }
            }

            // Store this off so we don't have to do activation processing next time
            _lastActiveWindow = activeWindow;
        }

        internal static void SetActiveToolStrip(ToolStrip toolStrip, bool menuKeyPressed)
        {
            if (!InMenuMode && menuKeyPressed)
            {
                Instance.ShowUnderlines = true;
            }

            Instance.SetActiveToolStripCore(toolStrip);
        }

        internal static void SetActiveToolStrip(ToolStrip toolStrip)
            => Instance.SetActiveToolStripCore(toolStrip);

        private void SetActiveToolStripCore(ToolStrip toolStrip)
        {
            if (toolStrip is null)
            {
                return;
            }

            if (toolStrip.IsDropDown)
            {
                // For something that never closes, don't use menu mode.
                ToolStripDropDown dropDown = (ToolStripDropDown)toolStrip;

                if (!dropDown.AutoClose)
                {
                    // Store off the current active window
                    _activeWindow = GetActiveWindowRoot() ?? _activeWindow;

                    // Don't actually enter menu mode.
                    return;
                }
            }

            toolStrip.KeyboardActive = true;

            if (_inputFilterQueue is null)
            {
                // Use list because we want to be able to remove at any point.
                _inputFilterQueue = [];
            }
            else
            {
                ToolStrip? currentActiveToolStrip = GetActiveToolStripInternal();

                // ToolStrip dropdowns push/pull their activation based on visibility.
                // we have to account for the toolstrips that aren't dropdowns
                if (currentActiveToolStrip is not null)
                {
                    if (!currentActiveToolStrip.IsDropDown)
                    {
                        _inputFilterQueue.Remove(currentActiveToolStrip);
                    }
                    else if (toolStrip.IsDropDown
                        && (ToolStripDropDown.GetFirstDropDown(toolStrip)
                            != ToolStripDropDown.GetFirstDropDown(currentActiveToolStrip)))
                    {
                        _inputFilterQueue.Remove(currentActiveToolStrip);

                        ToolStripDropDown currentActiveToolStripDropDown = (ToolStripDropDown)currentActiveToolStrip;
                        currentActiveToolStripDropDown.DismissAll();
                    }
                }
            }

            // Reset the toplevel toolstrip
            _toplevelToolStrip = null;

            if (!_inputFilterQueue.Contains(toolStrip))
            {
                _inputFilterQueue.Add(toolStrip);
            }

            if (!InMenuMode && _inputFilterQueue.Count > 0)
            {
                EnterMenuModeCore();
            }
        }

        internal static void SuspendMenuMode()
        {
            Instance._suspendMenuMode = true;
        }

        internal static void ResumeMenuMode()
        {
            Instance._suspendMenuMode = false;
        }

        internal static void RemoveActiveToolStrip(ToolStrip toolStrip)
        {
            Instance.RemoveActiveToolStripCore(toolStrip);
        }

        private void RemoveActiveToolStripCore(ToolStrip toolStrip)
        {
            // Precautionary - remove the active toplevel toolstrip.
            _toplevelToolStrip = null;
            _inputFilterQueue?.Remove(toolStrip);
        }

        private static bool IsKeyMessage(int msg) => msg is >= 0x100 and <= 0x109;

        public bool PreFilterMessage(ref Message m)
        {
            if (_suspendMenuMode)
            {
                return false;
            }

            ToolStrip? activeToolStrip = GetActiveToolStrip();
            if (activeToolStrip is null)
            {
                return false;
            }

            if (activeToolStrip.IsDisposed)
            {
                RemoveActiveToolStripCore(activeToolStrip);
                return false;
            }

            CheckActivation();

            if (IsKeyMessage(m.Msg) && GetActiveToolStrip() is { IsDisposed: false } target && !target.ContainsFocus)
            {
                // Route all keyboard messages to the active toolstrip (NTKeyboard honors the new target).
                m.HWnd = target.HandleInternal;
            }

            _ = GetCurrentTopLevelToolStrip();
            return false;
        }
    }
}
