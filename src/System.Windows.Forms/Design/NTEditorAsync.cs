// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Design;

/// <summary>
///  The editors of the library have one implementation for <see cref="System.Drawing.Design.UITypeEditor.EditValue(System.ComponentModel.ITypeDescriptorContext?, IServiceProvider, object?)"/>
///  and <see cref="System.Drawing.Design.UITypeEditor.EditValueAsync"/>: an asynchronous method with a
///  <c>nonBlocking</c> argument. With <see langword="false"/> every call below blocks and returns a completed task,
///  so the method runs synchronously to its end and the synchronous EditValue takes its result.
/// </summary>
internal static class NTEditorAsync
{
    internal static Task DropDown(IWindowsFormsEditorService service, Control control, bool nonBlocking)
    {
        if (nonBlocking)
        {
            return service.DropDownControlAsync(control);
        }

        service.DropDownControl(control);
        return Task.CompletedTask;
    }

    internal static Task<DialogResult> ShowDialog(IWindowsFormsEditorService? service, Form dialog, bool nonBlocking)
        => nonBlocking
            ? service is not null ? service.ShowDialogAsync(dialog) : dialog.ShowDialogAsync()
            : Task.FromResult(service is not null ? service.ShowDialog(dialog) : dialog.ShowDialog());

    internal static Task<DialogResult> ShowDialog(CommonDialog dialog, bool nonBlocking)
        => nonBlocking ? dialog.ShowDialogAsync() : Task.FromResult(dialog.ShowDialog());

    /// <summary>Shows a common dialog over <paramref name="owner"/> (a dialog of an editor, or the window the editor was opened from).</summary>
    internal static Task<DialogResult> ShowDialog(CommonDialog dialog, IWin32Window? owner, bool nonBlocking)
        => nonBlocking ? dialog.ShowDialogAsync(owner) : Task.FromResult(dialog.ShowDialog(owner));

    /// <summary>Observes a task nobody awaits: its exception goes to <see cref="Application.OnThreadException"/>.</summary>
    internal static async void Forget(Task task)
    {
        try
        {
            await task.ConfigureAwait(true);
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Application.OnThreadException(ex);
        }
    }
}
