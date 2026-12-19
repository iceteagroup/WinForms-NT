// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Drawing.Design;

namespace System.Windows.Forms.Design;

/// <summary>
///  Provides an editor for filenames.
/// </summary>
public class FileNameEditor : UITypeEditor
{
    // The strings of System.Windows.Forms.Design (copied into SR.resx with their translations).
    private static string GenericFileFilter => SR.GenericFileFilter;
    private static string GenericOpenFile => SR.GenericOpenFile;

    private OpenFileDialog? _openFileDialog;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (!provider.TryGetService(out IWindowsFormsEditorService? _))
        {
            return value;
        }

        if (_openFileDialog is null)
        {
            _openFileDialog = new OpenFileDialog();
            InitializeDialog(_openFileDialog);
        }

        if (value is string stringValue)
        {
            _openFileDialog.FileName = stringValue;
        }

        if (await NTEditorAsync.ShowDialog(_openFileDialog, NTEditorUI.Owner(provider), nonBlocking).ConfigureAwait(true) == DialogResult.OK)
        {
            return _openFileDialog.FileName;
        }

        return value;
    }

    /// <inheritdoc />
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    /// <summary>
    ///  Initializes the open file dialog when it is created. This gives you an opportunity to
    ///  configure the dialog as you please. The default implementation provides a generic file
    ///  filter and title.
    /// </summary>
    protected virtual void InitializeDialog(OpenFileDialog openFileDialog)
    {
        ArgumentNullException.ThrowIfNull(openFileDialog);

        openFileDialog.Filter = GenericFileFilter;
        openFileDialog.Title = GenericOpenFile;
    }
}
