// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;

using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  Specifies the base class used for displaying dialog boxes on the screen.
/// </summary>
/// <remarks>
///  <para>
///   WinForms-NT: the common dialogs are managed forms (no comdlg32/IFileDialog). <see cref="RunDialog(IntPtr)"/>
///   receives the managed identifier of the owner window (<see cref="Control.Handle"/>); the built-in dialogs show
///   their form owned by that control. <see cref="HookProc"/> and <see cref="OwnerWndProc"/> are never called.
///  </para>
/// </remarks>
[ToolboxItemFilter("System.Windows.Forms")]
public abstract class CommonDialog : Component
{
    private static readonly object s_helpRequestEvent = new();

    private bool _inShowDialog;

    /// <summary>
    ///  Initializes a new instance of the <see cref="CommonDialog"/> class.
    /// </summary>
    public CommonDialog()
    {
    }

    /// <summary>
    ///  Gets or sets an object that contains data about the control.
    /// </summary>
    [SRCategory(nameof(SR.CatData))]
    [Localizable(false)]
    [Bindable(true)]
    [SRDescription(nameof(SR.ControlTagDescr))]
    [DefaultValue(null)]
    [TypeConverter(typeof(StringConverter))]
    public object? Tag { get; set; }

    /// <summary>
    ///  WinForms-NT: whether <see cref="OpenFileDialog"/>, <see cref="SaveFileDialog"/> and
    ///  <see cref="FolderBrowserDialog"/> show the system's own dialog on platforms that have one (the dialogs of
    ///  Windows, macOS's panels, the desktop's file chooser on Linux through the XDG desktop portal, the document picker
    ///  of Android and iOS, the browser's file chooser) instead of the managed dialog. <see langword="true"/> by default;
    ///  <see cref="NativeUI.Dialogs"/> set to <see cref="NativeUIMode.Nt"/> turns it off for every dialog. The other
    ///  common dialogs ignore it.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [Description("WinForms-NT: whether the file dialogs show the system's own dialog where the platform has one.")]
    public bool UseNativeDialog { get; set; } = true;

    /// <summary>
    ///  The system picker of the platform, when this dialog shows it: <see cref="UseNativeDialog"/>,
    ///  <see cref="NativeUI.Dialogs"/>, a platform that has one, and no MCP agent driving the application (docs/MCP.md):
    ///  an agent cannot work the system's own dialog, so the managed one is shown, unless
    ///  <see cref="NativeUI.McpNativeDialogs"/> is set.
    /// </summary>
    private protected IPlatformFilePicker? NTSystemPicker
        => UseNativeDialog && NativeUI.Dialogs == NativeUIMode.Native && NTPlatform.IsInitialized && !McpHost.UsesManagedDialogs ? NTPlatform.Current.Device?.FilePicker : null;

    /// <summary>
    ///  The system's own Open, Save and folder dialogs of a desktop platform (Windows, macOS, Linux with the XDG desktop
    ///  portal), when this dialog shows them: the same conditions as <see cref="NTSystemPicker"/>. The owner's window
    ///  answers first (a window of a backend other than the process's platform: a designer's editor dialogs), then the
    ///  platform.
    /// </summary>
    private protected IPlatformSystemFileDialogs? NTSystemDialogs
        => UseNativeDialog && NativeUI.Dialogs == NativeUIMode.Native && NTPlatform.IsInitialized && !McpHost.UsesManagedDialogs
            ? NTOwnerWindow as IPlatformSystemFileDialogs ?? NTPlatform.Current as IPlatformSystemFileDialogs
            : null;

    /// <summary>The window of the owner the dialog is shown for (or of the active form).</summary>
    private IPlatformWindow? NTOwnerWindow
        => (NTOwner ?? Form.ActiveForm) is { IsDisposed: false } control ? control.NTTopLevel?.Window : null;

    /// <summary>
    ///  Shows a system dialog of <see cref="NTSystemDialogs"/> owned by the owner's window: the windows of the application
    ///  are disabled while it is open, as by a modal form. Null: the system dialog could not be shown.
    /// </summary>
    private protected Task<PlatformSystemFileResult?> NTShowSystemDialogAsync(IPlatformSystemFileDialogs dialogs, PlatformSystemFileRequest request)
    {
        IPlatformWindow? owner = NTOwnerWindow;
        return NTDialogs.RunSystemDialogAsync(() => dialogs.ShowFileDialogAsync(owner, request));
    }

    /// <summary>
    ///  <see cref="NTShowSystemDialogAsync"/> for <see cref="RunDialog"/>: a modal loop until the dialog closes.
    ///  <paramref name="ended"/> is set when the loop was ended by <see cref="Application.Exit()"/>.
    /// </summary>
    private protected PlatformSystemFileResult? NTShowSystemDialog(IPlatformSystemFileDialogs dialogs, PlatformSystemFileRequest request, out bool ended)
    {
        Task<PlatformSystemFileResult?> task = NTShowSystemDialogAsync(dialogs, request);
        PlatformSystemFileResult? result = Devices.NTDeviceTasks.Wait(task);
        ended = !task.IsCompleted;
        return result;
    }

    /// <summary>
    ///  Occurs when the user clicks the Help button on a common dialog box.
    /// </summary>
    [SRDescription(nameof(SR.CommonDialogHelpRequested))]
    public event EventHandler? HelpRequest
    {
        add => Events.AddHandler(s_helpRequestEvent, value);
        remove => Events.RemoveHandler(s_helpRequestEvent, value);
    }

    /// <summary>
    ///  The owner the dialog is being shown for (set during <see cref="ShowDialog(IWin32Window?)"/>).
    /// </summary>
    private protected Control? NTOwner { get; private set; }

    /// <summary>The owner of the dialog being shown.</summary>
    internal Control? NTOwnerControl => NTOwner;

    /// <summary>
    ///  Defines the common dialog box hook procedure that is overridden to add specific functionality to a common
    ///  dialog box. WinForms-NT: never called (there is no native dialog).
    /// </summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected virtual IntPtr HookProc(IntPtr hWnd, int msg, IntPtr wparam, IntPtr lparam) => IntPtr.Zero;

    /// <summary>
    ///  Raises the <see cref="HelpRequest"/> event.
    /// </summary>
    protected virtual void OnHelpRequest(EventArgs e)
    {
        EventHandler? handler = (EventHandler?)Events[s_helpRequestEvent];
        handler?.Invoke(this, e);
    }

    /// <summary>The Help button of a managed common dialog was clicked.</summary>
    internal void NTRaiseHelpRequest()
    {
        try
        {
            OnHelpRequest(EventArgs.Empty);
        }
        catch (Exception e) when (!e.IsCriticalException())
        {
            Application.OnThreadException(e);
        }
    }

    /// <summary>
    ///  Defines the owner window procedure that is overridden to add specific functionality to a common dialog box.
    ///  WinForms-NT: never called (there are no window messages).
    /// </summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected virtual IntPtr OwnerWndProc(IntPtr hWnd, int msg, IntPtr wparam, IntPtr lparam) => IntPtr.Zero;

    /// <summary>
    ///  When overridden in a derived class, resets the properties of a common dialog to their default values.
    /// </summary>
    public abstract void Reset();

    /// <summary>
    ///  When overridden in a derived class, specifies a common dialog box.
    /// </summary>
    protected abstract bool RunDialog(IntPtr hwndOwner);

    /// <summary>
    ///  Runs a common dialog box.
    /// </summary>
    public DialogResult ShowDialog() => ShowDialog(owner: null);

    /// <summary>
    ///  Runs a common dialog box, parented to the given IWin32Window.
    /// </summary>
    public DialogResult ShowDialog(IWin32Window? owner)
    {
        if (!SystemInformation.UserInteractive)
        {
            throw new InvalidOperationException(SR.CantShowModalOnNonInteractive);
        }

        if (_inShowDialog)
        {
            return DialogResult.Cancel;
        }

        _inShowDialog = true;
        try
        {
            NTOwner = NTDialogs.ResolveOwner(owner);
            _ntThemeSource = owner as Control ?? NTOwner;
#pragma warning disable WFNT0001 // Handles are managed identifiers in WinForms-NT.
            IntPtr hwndOwner = NTOwner is { IsDisposed: false } control ? control.Handle : IntPtr.Zero;
#pragma warning restore WFNT0001
            return RunDialog(hwndOwner) ? DialogResult.OK : DialogResult.Cancel;
        }
        finally
        {
            NTOwner = null;
            _inShowDialog = false;
        }
    }

    /// <summary>
    ///  WinForms-NT: runs the common dialog box without blocking the calling code: the task completes with
    ///  <see cref="DialogResult.OK"/> or <see cref="DialogResult.Cancel"/> when the user has closed the dialog, and the
    ///  properties of the dialog (the color, the font, the file names...) are set by then. Works on every platform,
    ///  also where <see cref="Application.CanBlock"/> is <see langword="false"/>. A dialog derived from
    ///  <see cref="CommonDialog"/> outside the library has only the synchronous <see cref="RunDialog"/>: it runs
    ///  there, blocking, and the task is complete when the method returns.
    /// </summary>
    public Task<DialogResult> ShowDialogAsync() => ShowDialogAsync(owner: null);

    /// <summary>
    ///  WinForms-NT: runs the common dialog box, parented to the given IWin32Window, without blocking the calling
    ///  code. See <see cref="ShowDialogAsync()"/>.
    /// </summary>
    public Task<DialogResult> ShowDialogAsync(IWin32Window? owner)
    {
        if (!SystemInformation.UserInteractive)
        {
            throw new InvalidOperationException(SR.CantShowModalOnNonInteractive);
        }

        if (_inShowDialog)
        {
            return Task.FromResult(DialogResult.Cancel);
        }

        _inShowDialog = true;
        Task<bool>? run;
        try
        {
            NTOwner = NTDialogs.ResolveOwner(owner);
            _ntThemeSource = owner as Control ?? NTOwner;
            run = NTRunDialogAsync();
            if (run is null)
            {
#pragma warning disable WFNT0001 // Handles are managed identifiers in WinForms-NT.
                IntPtr hwndOwner = NTOwner is { IsDisposed: false } control ? control.Handle : IntPtr.Zero;
#pragma warning restore WFNT0001
                run = Task.FromResult(RunDialog(hwndOwner));
            }
        }
        catch
        {
            NTOwner = null;
            _inShowDialog = false;
            throw;
        }

        return Complete(run);

        async Task<DialogResult> Complete(Task<bool> task)
        {
            try
            {
                return await task.ConfigureAwait(true) ? DialogResult.OK : DialogResult.Cancel;
            }
            finally
            {
                NTOwner = null;
                _inShowDialog = false;
            }
        }
    }

    /// <summary>
    ///  Shows a common dialog of the library itself: blocking where the platform can block (<paramref name="completed"/>
    ///  is called with the result before the method returns), else without a nested loop (<see cref="DialogResult.None"/>
    ///  is returned at once and <paramref name="completed"/> is called when the dialog has closed).
    /// </summary>
    internal DialogResult NTShowDialogOrBegin(IWin32Window? owner, Action<DialogResult>? completed)
    {
        if (Application.CanBlock)
        {
            DialogResult result = ShowDialog(owner);
            completed?.Invoke(result);
            return result;
        }

        MessageBox.NTForget(ShowDialogAsync(owner), completed);
        return DialogResult.None;
    }

    /// <summary>
    ///  The asynchronous <see cref="RunDialog"/> of the built-in dialogs (<see langword="null"/>: the dialog has only
    ///  the synchronous one). The default shows the form of <see cref="NTCreateSession"/>.
    /// </summary>
    private protected virtual Task<bool>? NTRunDialogAsync() => NTRunSessionAsync();

    /// <summary>The asynchronous run of <see cref="NTCreateSession"/>; <see langword="null"/> when the dialog has no session.</summary>
    private protected Task<bool>? NTRunSessionAsync()
    {
        NTDialogSession? created = NTCreateThemedSession();
        return created is { } session ? Run(session) : null;

        async Task<bool> Run(NTDialogSession session)
        {
            try
            {
                Control? owner = NTOwner;
                NTShowing?.Invoke(this, session.Form);
                DialogResult result = await (owner is { Visible: true, IsDisposed: false } ? session.Form.ShowDialogAsync(owner) : session.Form.ShowDialogAsync()).ConfigureAwait(true);
                return session.Complete(result == DialogResult.OK);
            }
            finally
            {
                session.Form.Dispose();
                session.Cleanup?.Invoke();
            }
        }
    }

    /// <summary>
    ///  The form of a built-in common dialog and what follows when it closes (<see cref="NTDialogSession.Complete"/>
    ///  gets whether the user accepted, copies the result to the dialog's properties and returns the result of
    ///  RunDialog), so that <see cref="ShowDialog()"/> and <see cref="ShowDialogAsync()"/> share them.
    /// </summary>
    private protected readonly record struct NTDialogSession(Form Form, Func<bool, bool> Complete, Action? Cleanup = null);

    /// <summary>The session of a built-in dialog; <see langword="null"/> for the dialogs that only override <see cref="RunDialog"/>.</summary>
    private protected virtual NTDialogSession? NTCreateSession() => null;

    /// <summary>The control the dialog is shown for, whose theme its form follows (Application.SetTheme(Control, ...)).</summary>
    private Control? _ntThemeSource;

    /// <summary><see cref="NTCreateSession"/> with the theme of the control the dialog is shown for.</summary>
    private NTDialogSession? NTCreateThemedSession()
    {
        NTDialogSession? session;
        using (NTTheme.Enter(_ntThemeSource))
        {
            session = NTCreateSession();
        }

        if (session is { } created)
        {
            created.Form.NTThemeSource = _ntThemeSource;
        }

        return session;
    }

    /// <summary>The synchronous run of <see cref="NTCreateSession"/> (the RunDialog of the built-in dialogs).</summary>
    private protected bool NTRunSession(IntPtr hwndOwner)
    {
        Application.ThrowIfCannotBlock($"{GetType().Name}.ShowDialog", "await dialog.ShowDialogAsync()");
        NTDialogSession session = NTCreateThemedSession() ?? throw new InvalidOperationException();
        try
        {
            return session.Complete(NTShowForm(session.Form, hwndOwner));
        }
        finally
        {
            session.Form.Dispose();
            session.Cleanup?.Invoke();
        }
    }

    /// <summary>Shows the managed form of a built-in common dialog, owned by the dialog's owner.</summary>
    private protected bool NTShowForm(Form form, IntPtr hwndOwner)
    {
        Control? owner = hwndOwner == IntPtr.Zero ? NTOwner : Control.FromHandle(hwndOwner) ?? NTOwner;
        NTShowing?.Invoke(this, form);
        DialogResult result = owner is { Visible: true, IsDisposed: false } ? form.ShowDialog(owner) : form.ShowDialog();
        return result == DialogResult.OK;
    }

    /// <summary>Raised when a built-in common dialog shows its form (tests drive the dialogs from here).</summary>
    internal static event EventHandler<Form>? NTShowing;

    /// <summary>Shows a secondary form of a common dialog (the printer properties of the print dialog) modally.</summary>
    internal DialogResult NTShowSecondaryForm(Form form, IWin32Window owner, Action<DialogResult> completed)
    {
        NTShowing?.Invoke(this, form);
        return form.NTShowDialogOrBegin(owner, completed);
    }
}
