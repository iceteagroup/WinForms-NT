// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Windows.Forms;
using System.Windows.Forms.Design;

namespace System.Drawing.Design;

/// <summary>
///  Provides a font editor that is used to visually select and configure a Font object.
/// </summary>
public class FontEditor : UITypeEditor
{
    private FontDialog? _fontDialog;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        // Even though we don't use the editor service this is historically what we did.
        if (!provider.TryGetService(out IWindowsFormsEditorService? _))
        {
            return value;
        }

        _fontDialog ??= new FontDialog
        {
            ShowApply = false,
            ShowColor = false,
            AllowVerticalFonts = false
        };

        if (value is Font fontValue)
        {
            _fontDialog.Font = fontValue;
        }

        // NT: the focus is restored to the control that had it (GetFocus/SetFocus).
        Control? focused = NTWindowManager.FocusedControl;
        try
        {
            if (await NTEditorAsync.ShowDialog(_fontDialog, nonBlocking).ConfigureAwait(true) == DialogResult.OK)
            {
                return _fontDialog.Font;
            }
        }
        finally
        {
            if (focused is { IsDisposed: false })
            {
                focused.Focus();
            }
        }

        return value;
    }

    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;
}
