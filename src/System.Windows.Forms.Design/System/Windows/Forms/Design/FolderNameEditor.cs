// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing.Design;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits a folder path by choosing the folder in a folder dialog, which starts at the current value. Derived editors
///  set the dialog up in <see cref="InitializeDialog"/>. Cancel keeps the value. WinForms-NT: written for this
///  assembly.
/// </summary>
public class FolderNameEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: true);

    private async Task<object?> NTEditValue(IServiceProvider provider, object? value, bool nonBlocking)
    {
        // Without an editor service nothing is shown, as with the other editors.
        if (NTEditorUI.Service(provider) is null || value is not (null or string))
        {
            return value;
        }

        using FolderBrowserDialog dialog = new();
        InitializeDialog(dialog);
        if (value is string { Length: > 0 } path)
        {
            dialog.SelectedPath = path;
        }

        DialogResult result = await NTEditorAsync.ShowDialog(dialog, NTEditorUI.Owner(provider), nonBlocking).ConfigureAwait(true);
        return result == DialogResult.OK ? dialog.SelectedPath : value;
    }

    /// <summary>Sets the folder dialog up before it is shown (its description; the default has one that asks for a folder).</summary>
    protected virtual void InitializeDialog(FolderBrowserDialog folderBrowserDialog)
    {
        ArgumentNullException.ThrowIfNull(folderBrowserDialog);
        folderBrowserDialog.Description = SR.NTFolderNameEditor_Description;
        folderBrowserDialog.UseDescriptionForTitle = true;
    }
}

/// <summary>Edits the folder a file or folder dialog starts in (InitialDirectory).</summary>
internal sealed class InitialDirectoryEditor : FolderNameEditor
{
    protected override void InitializeDialog(FolderBrowserDialog folderBrowserDialog)
    {
        base.InitializeDialog(folderBrowserDialog);
        folderBrowserDialog.Description = SR.NTFolderNameEditor_InitialDirectory;
    }
}

/// <summary>Edits the folder a folder dialog has selected (<see cref="FolderBrowserDialog.SelectedPath"/>).</summary>
internal sealed class SelectedPathEditor : FolderNameEditor
{
    protected override void InitializeDialog(FolderBrowserDialog folderBrowserDialog)
    {
        base.InitializeDialog(folderBrowserDialog);
        folderBrowserDialog.Description = SR.NTFolderNameEditor_SelectedPath;
    }
}

/// <summary>Edits the help file of a <see cref="HelpProvider"/> by choosing it in an Open dialog that lists help files.</summary>
internal sealed class HelpNamespaceEditor : FileNameEditor
{
    protected override void InitializeDialog(OpenFileDialog openFileDialog)
    {
        ArgumentNullException.ThrowIfNull(openFileDialog);
        openFileDialog.Filter = $"{SR.NTHelpNamespaceEditor_HelpFiles} (*.chm;*.col;*.hlp)|*.chm;*.col;*.hlp|{SR.GenericFileFilter}";
        openFileDialog.Title = SR.NTHelpNamespaceEditor_Title;
    }
}
