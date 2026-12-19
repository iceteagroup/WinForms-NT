// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Reflection;
using System.Windows.Forms;
using System.Windows.Forms.Design;

namespace System.Drawing.Design;

/// <summary>
///  Edits a <see cref="Cursor"/> in a drop-down that looks as Classic's: the standard cursors, each with its picture
///  in a framed box and its name. A click, or Enter on the selected row, picks one. WinForms-NT: written for this
///  assembly.
/// </summary>
public class CursorEditor : UITypeEditor
{
    // Classic's measures: a box of 32 for the picture in rows 4 higher, and a list of about 310 (8 rows).
    private static readonly Size s_picture = new(32, 32);
    private const int Rows = 8;

    /// <summary>The list can be made larger, as Classic's.</summary>
    public override bool IsDropDownResizable => true;

    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: true);

    private static async Task<object?> NTEditValue(IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (NTEditorUI.Service(provider) is not { } service || value is not (null or Cursor))
        {
            return value;
        }

        IReadOnlyList<NTPickerList.Item> items = Items();
        int selected = -1;
        for (int i = 0; i < items.Count && selected < 0; i++)
        {
            if (Equals(items[i].Value, value))
            {
                selected = i;
            }
        }

        NTPickerList.Item? picked = await NTPickerList.Pick(service, items, selected, nonBlocking, s_picture, framed: true, maxRows: Rows).ConfigureAwait(true);
        return picked is null ? value : picked.Value;
    }

    /// <summary>
    ///  The standard cursors, named and ordered as the converter of <see cref="Cursor"/> lists them (the order of
    ///  Classic's list, which is not alphabetical).
    /// </summary>
    internal static IReadOnlyList<NTPickerList.Item> Items()
    {
        List<NTPickerList.Item> items = [];
        TypeConverter converter = TypeDescriptor.GetConverter(typeof(Cursor));
        if (converter.GetStandardValuesSupported() && converter.GetStandardValues() is { } values)
        {
            foreach (object? value in values)
            {
                if (value is Cursor cursor)
                {
                    items.Add(new NTPickerList.Item(converter.ConvertToString(cursor) ?? cursor.ToString(), cursor, (graphics, bounds) => cursor.DrawStretched(graphics, bounds)));
                }
            }
        }

        return items;
    }
}
