// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Windows.Forms;
using System.Windows.Forms.Design;

namespace System.Drawing.Design;

/// <summary>
///  Provides an editor for visually picking a color.
/// </summary>
public partial class ColorEditor : UITypeEditor
{
    /// <summary>
    ///  Edits the given object value using the editor style provided by ColorEditor.GetEditStyle.
    /// </summary>
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (!provider.TryGetService(out IWindowsFormsEditorService? editorService))
        {
            return value;
        }

        using ColorUI? _colorUI = new(this);

        _colorUI.Start(editorService, value);
        await NTEditorAsync.DropDown(editorService, _colorUI, nonBlocking).ConfigureAwait(true);
        if (_colorUI.NTPendingDialog is { } pending)
        {
            // The dialog of a custom color, opened from the drop-down without blocking, is still open.
            await pending.ConfigureAwait(true);
        }

        if (_colorUI.Value is Color colorValue && colorValue != Color.Empty)
        {
            value = colorValue;
        }

        _colorUI.End();
        return value;
    }

    /// <inheritdoc />
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;

    /// <inheritdoc />
    public override bool GetPaintValueSupported(ITypeDescriptorContext? context) => true;

    /// <inheritdoc />
    public override void PaintValue(PaintValueEventArgs e)
    {
        if (e.Value is Color color)
        {
            using var brush = color.GetCachedSolidBrushScope();
            e.Graphics.FillRectangle(brush, e.Bounds);
        }
    }
}
