// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  A task dialog allows to display information and get simple input from the user. It is similar to a
///  <see cref="MessageBox"/> but provides additional features.
/// </summary>
/// <remarks>
///  <para>
///   WinForms-NT: the dialog is a managed form (<see cref="NTTaskDialogForm"/>) built from the bound
///   <see cref="TaskDialogPage"/>, not the comctl32 task dialog. The upstream page and control classes are kept; the
///   notifications of the native dialog (created, navigated, button clicked, radio button clicked, expando button
///   clicked, verification clicked, help, hyperlink clicked, destroyed) are raised by the form in the same order.
///  </para>
/// </remarks>
public partial class TaskDialog : IWin32Window
{
    private TaskDialogPage? _boundPage;
    private NTTaskDialogForm? _form;
    private bool _raisedPageCreated;
    private bool _isInNavigate;
    private bool _suppressButtonClickedEvent;
    private bool _closed;

    // How many button click handlers are on the stack, and the stack depth at the last navigation: a navigation in a
    // Click handler cancels the closing of the dialog by that click (TDN_NAVIGATED in the native dialog).
    private (int stackCount, int navigationIndex) _buttonClickNavigationCounter;

    private (TaskDialogButton button, int buttonID)? _resultButton;

    private TaskDialog()
    {
    }

    /// <summary>Raised when a task dialog form has been created and is about to be shown (tests).</summary>
    internal static event EventHandler<TaskDialog>? NTShowing;

    /// <summary>
    ///  Gets the window handle of the task dialog window, or <see cref="IntPtr.Zero"/> if the dialog is currently not
    ///  being shown.
    /// </summary>
    public IntPtr Handle
    {
        get
        {
#pragma warning disable WFNT0001 // Handles are managed identifiers in WinForms-NT.
            return _form is { IsHandleCreated: true } form ? form.Handle : IntPtr.Zero;
#pragma warning restore WFNT0001
        }
    }

    internal bool IsShown => _form is not null;

    internal bool IsHandleCreated => _form is { IsHandleCreated: true };

    internal int RadioButtonClickedStackCount { get; set; }

    /// <summary>The managed dialog window (tests).</summary>
    internal NTTaskDialogForm? NTForm => _form;

    internal TaskDialogPage? NTBoundPage => _boundPage;

    private static bool IsTaskDialogButtonCommitting(TaskDialogButton? button)
    {
        // All custom buttons and the standard buttons except a shown "Help" button close the dialog.
        return !(button?.IsCreated == true && button.IsStandardButton &&
            button.StandardButtonResult == TaskDialogResult.Help);
    }

    private static TaskDialogButton CreatePlaceholderButton(TaskDialogResult result)
    {
        return new TaskDialogButton(result)
        {
            Visible = false
        };
    }

    /// <summary>Shows the task dialog asynchronously (centered on the screen).</summary>
    public static Task<TaskDialogButton> ShowDialogAsync(
        TaskDialogPage page,
        TaskDialogStartupLocation startupLocation = TaskDialogStartupLocation.CenterScreen)
            => ShowDialogAsync(IntPtr.Zero, page.OrThrowIfNull(), startupLocation);

    /// <summary>Shows the task dialog with the specified owner asynchronously.</summary>
    public static Task<TaskDialogButton> ShowDialogAsync(
        IWin32Window owner,
        TaskDialogPage page,
        TaskDialogStartupLocation startupLocation = TaskDialogStartupLocation.CenterOwner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(page);
        return ShowAsyncCore(() => NTDialogs.ResolveOwner(owner), page, startupLocation);
    }

    /// <summary>Shows the task dialog with the specified owner asynchronously.</summary>
    public static Task<TaskDialogButton> ShowDialogAsync(
        IntPtr hwndOwner,
        TaskDialogPage page,
        TaskDialogStartupLocation startupLocation = TaskDialogStartupLocation.CenterOwner)
    {
        ArgumentNullException.ThrowIfNull(page);
        return ShowAsyncCore(() => (hwndOwner == IntPtr.Zero ? null : Control.FromHandle(hwndOwner)) ?? NTDialogs.ResolveOwner(null), page, startupLocation);
    }

    // WinForms-NT: no nested message loop (the form is shown with Form.ShowDialogAsync), so the asynchronous methods
    // also work where the platform cannot block (Application.CanBlock).
    private static Task<TaskDialogButton> ShowAsyncCore(Func<Control?> resolveOwner, TaskDialogPage page, TaskDialogStartupLocation startupLocation)
    {
        TaskCompletionSource<TaskDialogButton> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        NTDispatcher.Post(async () =>
        {
            try
            {
                TaskDialog dialog = new();
                Control? owner = resolveOwner();
                NTTaskDialogForm form = dialog.BeginShow(owner, page, startupLocation);
                try
                {
                    try
                    {
                        await (owner is { Visible: true } ? form.ShowDialogAsync(owner) : form.ShowDialogAsync()).ConfigureAwait(true);
                    }
                    finally
                    {
                        dialog.OnFormDestroyed();
                    }

                    completion.TrySetResult(dialog.ResultButton());
                }
                finally
                {
                    dialog.EndShow(form);
                }
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
        });

        return completion.Task;
    }

    /// <summary>Shows the task dialog (modal, owned by the active window).</summary>
    public static TaskDialogButton ShowDialog(
        TaskDialogPage page,
        TaskDialogStartupLocation startupLocation = TaskDialogStartupLocation.CenterOwner)
            => ShowDialog(IntPtr.Zero, page.OrThrowIfNull(), startupLocation);

    /// <summary>Shows the task dialog with the specified owner.</summary>
    public static TaskDialogButton ShowDialog(
        IWin32Window owner,
        TaskDialogPage page,
        TaskDialogStartupLocation startupLocation = TaskDialogStartupLocation.CenterOwner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(page);
        TaskDialog dialog = new();
        return dialog.ShowDialogInternal(NTDialogs.ResolveOwner(owner), page, startupLocation);
    }

    /// <summary>Shows the task dialog with the specified owner window handle.</summary>
    public static TaskDialogButton ShowDialog(
        IntPtr hwndOwner,
        TaskDialogPage page,
        TaskDialogStartupLocation startupLocation = TaskDialogStartupLocation.CenterOwner)
    {
        ArgumentNullException.ThrowIfNull(page);
        Control? owner = hwndOwner == IntPtr.Zero ? null : Control.FromHandle(hwndOwner);
        TaskDialog dialog = new();
        return dialog.ShowDialogInternal(owner ?? NTDialogs.ResolveOwner(null), page, startupLocation);
    }

    private TaskDialogButton ShowDialogInternal(Control? owner, TaskDialogPage page, TaskDialogStartupLocation startupLocation)
    {
        Application.ThrowIfCannotBlock("TaskDialog.ShowDialog", "await TaskDialog.ShowDialogAsync(...)");
        NTTaskDialogForm form = BeginShow(owner, page, startupLocation);
        try
        {
            try
            {
                if (owner is { Visible: true })
                {
                    form.ShowDialog(owner);
                }
                else
                {
                    form.ShowDialog();
                }
            }
            finally
            {
                OnFormDestroyed();
            }

            return ResultButton();
        }
        finally
        {
            EndShow(form);
        }
    }

    /// <summary>Binds the page and builds the form (shared by ShowDialog and ShowDialogAsync).</summary>
    private NTTaskDialogForm BeginShow(Control? owner, TaskDialogPage page, TaskDialogStartupLocation startupLocation)
    {
        if (IsShown)
        {
            throw new InvalidOperationException(string.Format(SR.TaskDialogInstanceAlreadyShown, nameof(TaskDialog)));
        }

        page.Validate();
        page.Bind(this, out _, out _, out _, out _, out _, out _);
        _boundPage = page;
        NTTaskDialogForm? form = null;
        try
        {
            form = new(this, owner, startupLocation);
            _form = form;
            form.Build(page);
            form.Shown += (s, e) => OnFormCreated();
            NTShowing?.Invoke(null, this);
            return form;
        }
        catch
        {
            EndShow(form);
            throw;
        }
    }

    /// <summary>TDN_DESTROYED: the form has closed.</summary>
    private void OnFormDestroyed()
    {
        _closed = true;
        if (_raisedPageCreated)
        {
            _raisedPageCreated = false;
            try
            {
                _boundPage!.OnDestroyed(EventArgs.Empty);
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                Application.OnThreadException(ex);
            }
        }
    }

    /// <summary>The button the dialog was closed with.</summary>
    private TaskDialogButton ResultButton()
    {
        if (_resultButton is { } result)
        {
            return result.button;
        }

        // Closed without a button (Application.Exit, owner closed...): the Cancel result.
        return _boundPage!.GetBoundButtonByID((int)TaskDialogResult.Cancel) ?? CreatePlaceholderButton(TaskDialogResult.Cancel);
    }

    private void EndShow(NTTaskDialogForm? form)
    {
        form?.Dispose();
        _form = null;
        _resultButton = null;
        _raisedPageCreated = false;
        _closed = false;
        _boundPage?.Unbind();
        _boundPage = null;
    }

    /// <summary>TDN_CREATED: the page is shown.</summary>
    private void OnFormCreated()
    {
        if (_boundPage is null || _raisedPageCreated)
        {
            return;
        }

        try
        {
            _boundPage.ApplyInitialization();
            _raisedPageCreated = true;
            _boundPage.OnCreated(EventArgs.Empty);
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Application.OnThreadException(ex);
        }
    }

    /// <summary>
    ///  Closes the shown task dialog with <see cref="TaskDialogButton.Cancel"/> as resulting button.
    /// </summary>
    public void Close()
    {
        _suppressButtonClickedEvent = true;
        try
        {
            ClickButton((int)TaskDialogResult.Cancel, false);
        }
        finally
        {
            _suppressButtonClickedEvent = false;
        }
    }

    // -------------------------------------------------------------------------------------------------------------
    // TDM_* messages, sent by the page and its controls
    // -------------------------------------------------------------------------------------------------------------

    internal void SwitchProgressBarMode(bool marqueeProgressBar)
    {
        DenyIfDialogNotUpdatable();
        _form!.SetProgressMarqueeMode(marqueeProgressBar);
    }

    internal void SetProgressBarMarquee(bool enableMarquee, int animationSpeed = 0)
    {
        DenyIfDialogNotUpdatable();
        _form!.SetProgressMarquee(enableMarquee, animationSpeed);
    }

    internal void SetProgressBarRange(int min, int max)
    {
        DenyIfDialogNotUpdatable();
        _form!.SetProgressRange(min, max);
    }

    internal void SetProgressBarPosition(int pos)
    {
        DenyIfDialogNotUpdatable();
        _form!.SetProgressPosition(pos);
    }

    internal void SetProgressBarState(uint state)
    {
        DenyIfDialogNotUpdatable();
        _form!.SetProgressState((int)state);
    }

    internal void ClickCheckBox(bool isChecked, bool focus = false)
    {
        DenyIfDialogNotUpdatable();
        _form!.ClickCheckBox(isChecked, focus);
    }

    internal void SetButtonElevationRequiredState(int buttonID, bool requiresElevation)
    {
        DenyIfDialogNotUpdatable();
        _form!.SetButtonShield(buttonID, requiresElevation);
    }

    internal void SetButtonEnabled(int buttonID, bool enable)
    {
        DenyIfDialogNotUpdatable();
        _form!.SetButtonEnabled(buttonID, enable);
    }

    internal void SetRadioButtonEnabled(int radioButtonID, bool enable)
    {
        DenyIfDialogNotUpdatable();
        _form!.SetRadioButtonEnabled(radioButtonID, enable);
    }

    internal void ClickButton(int buttonID, bool checkWaitingForNavigation = true)
    {
        DenyIfDialogNotUpdatable(checkWaitingForNavigation);
        OnButtonClicked(buttonID);
    }

    internal void ClickRadioButton(int radioButtonID)
    {
        DenyIfDialogNotUpdatable();
        _form!.CheckRadioButton(radioButtonID);
    }

    internal void UpdateTextElement(TASKDIALOG_ELEMENTS element, string? text)
    {
        DenyIfDialogNotUpdatable();
        _form!.UpdateText(element, text ?? string.Empty);
    }

    internal void UpdateIconElement(TASKDIALOG_ICON_ELEMENTS element, TaskDialogIcon? icon)
    {
        DenyIfDialogNotUpdatable();
        _form!.UpdateIcon(element, icon);
    }

    internal void UpdateCaption(string? caption)
    {
        DenyIfDialogNotUpdatable();
        _form!.Text = GetCaption(caption);
    }

    /// <summary>The window title: the page caption, or the executable name when it is empty (like comctl32).</summary>
    internal static string GetCaption(string? caption)
    {
        if (TaskDialogPage.IsNativeStringNullOrEmpty(caption))
        {
            string? path = Environment.ProcessPath;
            return path is null ? string.Empty : Path.GetFileName(path);
        }

        return caption;
    }

    // -------------------------------------------------------------------------------------------------------------
    // Notifications from the form
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>TDN_BUTTON_CLICKED: a button was clicked (by the user or programmatically), or Escape/close.</summary>
    internal void OnButtonClicked(int buttonID)
    {
        if (_boundPage is null || _closed)
        {
            return;
        }

        bool applyButtonResult = true;
        try
        {
            TaskDialogButton? button = _boundPage.GetBoundButtonByID(buttonID);
            if (button is not null && !_suppressButtonClickedEvent)
            {
                checked
                {
                    _buttonClickNavigationCounter.stackCount++;
                }

                try
                {
                    applyButtonResult = button.HandleButtonClicked();

                    // A navigation in the Click handler keeps the dialog open.
                    if (_buttonClickNavigationCounter.navigationIndex >= _buttonClickNavigationCounter.stackCount)
                    {
                        applyButtonResult = false;
                    }
                }
                finally
                {
                    _buttonClickNavigationCounter.stackCount--;
                    _buttonClickNavigationCounter.navigationIndex = Math.Min(
                        _buttonClickNavigationCounter.navigationIndex,
                        _buttonClickNavigationCounter.stackCount);
                }
            }

            if (applyButtonResult && IsTaskDialogButtonCommitting(button))
            {
                if (_resultButton is not null)
                {
                    applyButtonResult = false;
                }
                else
                {
                    button ??= CreatePlaceholderButton((TaskDialogResult)buttonID);
                    _resultButton = (button, buttonID);
                }
            }
            else if (button?.IsStandardButton == true && button.StandardButtonResult == TaskDialogResult.Help && applyButtonResult)
            {
                // TDN_HELP for the shown Help button.
                _boundPage.OnHelpRequest(EventArgs.Empty);
                applyButtonResult = false;
            }
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Application.OnThreadException(ex);
            applyButtonResult = false;
        }

        if (applyButtonResult && _resultButton is not null && _form is not null)
        {
            _closed = true;
            _form.CloseWithResult();
        }
    }

    /// <summary>TDN_RADIO_BUTTON_CLICKED.</summary>
    internal void OnRadioButtonClicked(int radioButtonID)
    {
        TaskDialogRadioButton? radioButton = _boundPage?.GetBoundRadioButtonByID(radioButtonID);
        if (radioButton is null)
        {
            return;
        }

        checked
        {
            RadioButtonClickedStackCount++;
        }

        try
        {
            radioButton.HandleRadioButtonClicked();
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Application.OnThreadException(ex);
        }
        finally
        {
            RadioButtonClickedStackCount--;
        }
    }

    /// <summary>TDN_EXPANDO_BUTTON_CLICKED.</summary>
    internal void OnExpandoButtonClicked(bool expanded) => Raise(() => _boundPage?.Expander?.HandleExpandoButtonClicked(expanded));

    /// <summary>TDN_VERIFICATION_CLICKED.</summary>
    internal void OnVerificationClicked(bool isChecked) => Raise(() => _boundPage?.Verification?.HandleCheckBoxClicked(isChecked));

    /// <summary>TDN_HELP (F1).</summary>
    internal void OnHelp() => Raise(() => _boundPage?.OnHelpRequest(EventArgs.Empty));

    /// <summary>TDN_HYPERLINK_CLICKED.</summary>
    internal void OnLinkClicked(string href) => Raise(() => _boundPage?.OnLinkClicked(new TaskDialogLinkClickedEventArgs(href)));

    private static void Raise(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Application.OnThreadException(ex);
        }
    }

    // -------------------------------------------------------------------------------------------------------------
    // Navigation
    // -------------------------------------------------------------------------------------------------------------

    internal void Navigate(TaskDialogPage page)
    {
        DenyIfDialogNotUpdatable(checkWaitingForNavigation: false);

        if (RadioButtonClickedStackCount > 0)
        {
            throw new InvalidOperationException(string.Format(
                SR.TaskDialogCannotNavigateWithinRadioButtonCheckedChanged,
                $"{nameof(TaskDialogRadioButton)}.{nameof(TaskDialogRadioButton.CheckedChanged)}"));
        }

        if (_isInNavigate)
        {
            throw new InvalidOperationException(SR.TaskDialogCannotNavigateWithinNavigationEventHandler);
        }

        if (_resultButton is not null || _closed)
        {
            throw new InvalidOperationException(SR.TaskDialogCannotNavigateClosedDialog);
        }

        _isInNavigate = true;
        try
        {
            page.Validate();

            // TDN_DESTROYED of the current page is raised before navigating, like upstream.
            if (_raisedPageCreated)
            {
                _raisedPageCreated = false;
                _boundPage!.OnDestroyed(EventArgs.Empty);

                if (_resultButton is not null || _closed)
                {
                    throw new InvalidOperationException(SR.TaskDialogCannotNavigateClosedDialog);
                }

                page.Validate();
            }
        }
        finally
        {
            _isInNavigate = false;
        }

        page.Bind(this, out _, out _, out _, out _, out _, out _);

        // TDN_NAVIGATED: the new page replaces the old one; a click being handled must not close the dialog.
        _buttonClickNavigationCounter.navigationIndex = _buttonClickNavigationCounter.stackCount;
        _boundPage!.Unbind();
        _boundPage = page;
        _form!.Build(page);

        try
        {
            page.ApplyInitialization();
            _raisedPageCreated = true;
            page.OnCreated(EventArgs.Empty);
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Application.OnThreadException(ex);
        }
    }

    private void DenyIfDialogNotUpdatable(bool checkWaitingForNavigation = true)
    {
        _ = checkWaitingForNavigation;
        if (_form is null || _closed)
        {
            throw new InvalidOperationException(SR.TaskDialogCanUpdateStateOnlyWhenShown);
        }
    }

    // -------------------------------------------------------------------------------------------------------------
    // Icons
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>The image of a standard task dialog icon (SystemIcons; shields use the shield icon).</summary>
    internal static Bitmap? NTGetStandardIconImage(TaskDialogStandardIcon icon, int size)
    {
        Icon? source = icon switch
        {
            TaskDialogStandardIcon.Information => SystemIcons.Information,
            TaskDialogStandardIcon.Warning => SystemIcons.Warning,
            TaskDialogStandardIcon.Error => SystemIcons.Error,
            TaskDialogStandardIcon.Shield or TaskDialogStandardIcon.ShieldBlueBar or TaskDialogStandardIcon.ShieldGrayBar
                or TaskDialogStandardIcon.ShieldWarningYellowBar or TaskDialogStandardIcon.ShieldErrorRedBar
                or TaskDialogStandardIcon.ShieldSuccessGreenBar => SystemIcons.Shield,
            _ => null,
        };

        if (source is null)
        {
            return null;
        }

        using Icon sized = new(source, size, size);
        Bitmap bitmap = sized.ToBitmap();
        if (bitmap.Width != size)
        {
            Bitmap scaled = new(bitmap, size, size);
            bitmap.Dispose();
            return scaled;
        }

        return bitmap;
    }

    /// <summary>The color of the bar behind the heading for the shield icons with a bar.</summary>
    internal static Color? NTGetIconBarColor(TaskDialogIcon? icon)
    {
        if (icon?.IsStandardIcon != true)
        {
            return null;
        }

        return icon.StandardIcon switch
        {
            TaskDialogStandardIcon.ShieldBlueBar => Color.FromArgb(0x04, 0x50, 0x9C),
            TaskDialogStandardIcon.ShieldGrayBar => Color.FromArgb(0x9D, 0x8F, 0x7F),
            TaskDialogStandardIcon.ShieldWarningYellowBar => Color.FromArgb(0xEC, 0xC8, 0x2F),
            TaskDialogStandardIcon.ShieldErrorRedBar => Color.FromArgb(0xC0, 0x22, 0x28),
            TaskDialogStandardIcon.ShieldSuccessGreenBar => Color.FromArgb(0x2D, 0x8D, 0x34),
            _ => null,
        };
    }
}
