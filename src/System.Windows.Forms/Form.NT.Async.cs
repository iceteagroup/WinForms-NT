// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

// The asynchronous Show methods of Form (upstream Form.cs), and OnGetDpiScaledSize. WinForms-NT: ShowDialogAsync runs
// no nested message loop, so it also works where the platform cannot block (Application.CanBlock, docs/WASM.md).
public partial class Form
{
    private readonly Lock _asyncLock = new();
    private TaskCompletionSource? _nonModalFormCompletion;
    private TaskCompletionSource<DialogResult>? _modalFormCompletion;

    /// <summary>
    ///  Displays the form asynchronously, by setting its <see cref="Control.Visible"/> property to
    ///  <see langword="true"/>. The task completes when the form is closed or disposed.
    /// </summary>
    public Task ShowAsync(IWin32Window? owner = null)
    {
        lock (_asyncLock)
        {
            if (_nonModalFormCompletion is not null || _modalFormCompletion is not null)
            {
                throw new InvalidOperationException(SR.Form_HasAlreadyBeenShownAsync);
            }

            _nonModalFormCompletion = new(new WeakReference<Form>(this), TaskCreationOptions.RunContinuationsAsynchronously);
        }

        if (SynchronizationContext.Current is null)
        {
            WindowsFormsSynchronizationContext.InstallIfNeeded();
        }

        SynchronizationContext syncContext = SynchronizationContext.Current
            ?? throw new InvalidOperationException(SR.FormOrTaskDialog_NoSyncContextForShowAsync);

        TaskCompletionSource completion = _nonModalFormCompletion;
        syncContext.Post(_ =>
        {
            try
            {
                Show(owner);
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
                _nonModalFormCompletion = null;
            }
        }, null);

        return completion.Task;
    }

    private protected override bool SuppressApplicationOnThreadException(Exception ex)
    {
        lock (_asyncLock)
        {
            if (_nonModalFormCompletion is not TaskCompletionSource completion)
            {
                return false;
            }

            completion.TrySetException(ex);
            return true;
        }
    }

    /// <summary>Displays this form as a modal dialog box with no owner window, asynchronously.</summary>
    public Task<DialogResult> ShowDialogAsync() => ShowDialogAsyncInternal(owner: null);

    /// <summary>Displays this form as a modal dialog box with the specified owner, asynchronously.</summary>
    public Task<DialogResult> ShowDialogAsync(IWin32Window owner) => ShowDialogAsyncInternal(owner);

    private Task<DialogResult> ShowDialogAsyncInternal(IWin32Window? owner)
    {
        lock (_asyncLock)
        {
            if (_nonModalFormCompletion is not null || _modalFormCompletion is not null)
            {
                throw new InvalidOperationException(SR.Form_HasAlreadyBeenShownAsync);
            }

            _modalFormCompletion = new TaskCompletionSource<DialogResult>(
                state: new WeakReference<Form>(this),
                creationOptions: TaskCreationOptions.RunContinuationsAsynchronously);
        }

        if (SynchronizationContext.Current is null)
        {
            WindowsFormsSynchronizationContext.InstallIfNeeded();
        }

        SynchronizationContext syncContext = SynchronizationContext.Current
            ?? throw new InvalidOperationException(SR.FormOrTaskDialog_NoSyncContextForShowAsync);

        // No nested message loop: the form is shown as a modal dialog (NTBeginModal, as ShowDialog does), and the
        // task completes when the loop of the application finds the dialog closed (Application.NTBeginWait).
        TaskCompletionSource<DialogResult> completion = _modalFormCompletion;
        syncContext.Post(_ =>
        {
            NTModalSession session;
            try
            {
                session = NTBeginModal(owner);
            }
            catch (Exception ex)
            {
                _modalFormCompletion = null;
                completion.TrySetException(ex);
                return;
            }

            void End(Exception? exception)
            {
                try
                {
                    NTEndModal(session);
                }
                catch (Exception ex)
                {
                    exception ??= ex;
                }

                _modalFormCompletion = null;
                if (exception is null)
                {
                    completion.TrySetResult(DialogResult);
                }
                else
                {
                    completion.TrySetException(exception);
                }
            }

            if (session.Shown)
            {
                Application.NTBeginWait(NTModalDone, End);
            }
            else
            {
                End(null);
            }
        }, null);

        return completion.Task;
    }

    /// <summary>
    ///  Shows a dialog of the library itself: blocking where the platform can block (<paramref name="completed"/> is
    ///  called with the result before the method returns, and the result is returned), else without a nested loop
    ///  (<see cref="DialogResult.None"/> is returned at once and <paramref name="completed"/> is called when the
    ///  dialog has closed). What depends on the result goes in <paramref name="completed"/>, which also disposes the
    ///  form if the caller owns it.
    /// </summary>
    internal DialogResult NTShowDialogOrBegin(IWin32Window? owner, Action<DialogResult>? completed)
    {
        if (Application.CanBlock)
        {
            DialogResult result = owner is null ? ShowDialog() : ShowDialog(owner);
            completed?.Invoke(result);
            return result;
        }

        MessageBox.NTForget(owner is null ? ShowDialogAsync() : ShowDialogAsync(owner), completed);
        return DialogResult.None;
    }

    /// <summary>
    ///  Allows a derived form to compute its size for a new DPI (WM_GETDPISCALEDSIZE). WinForms-NT works in logical
    ///  pixels (the platform scales the surfaces), so the DPI of a form does not change: it is never called by the
    ///  framework. Returns <see langword="false"/> (use the linear scaling).
    /// </summary>
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual bool OnGetDpiScaledSize(int deviceDpiOld, int deviceDpiNew, ref Size desiredSize) => false;
}
