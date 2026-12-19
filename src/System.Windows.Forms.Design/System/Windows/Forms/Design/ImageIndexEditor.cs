// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;
using System.Globalization;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits an image index or an image key (ImageIndex and ImageKey of buttons, labels, tab pages, tool strip items,
///  list view items, tree nodes...) in a drop-down: first the values that stand for no image, named as the
///  property's converter names them ("(none)"; for a tree node "(default)", the tree's image, and "(none)"), then
///  the images of the related image list, each with its picture and its index (or key). The image list is found
///  from the object edited: the property the <see cref="RelatedImageListAttribute"/> names, else its ImageList
///  property, else its owner's. The editor also paints the image as the value's picture in a property grid.
///  Closing the drop-down without a pick keeps the value. WinForms-NT: written for this assembly.
/// </summary>
internal class ImageIndexEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;

    public override bool GetPaintValueSupported(ITypeDescriptorContext? context) => NTFindImageList(context) is not null;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private static async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (NTEditorUI.Service(provider) is not { } service)
        {
            return value;
        }

        bool byKey = (context?.PropertyDescriptor?.PropertyType ?? value?.GetType()) == typeof(string);
        ImageList? images = NTFindImageList(context);
        IReadOnlyList<NTPickerList.Item> items = NTItems(context, images, byKey);

        // The row of the value; a hint row is never selected (its value is null, as an unset key is).
        object? current = byKey ? value ?? "" : value;
        int selected = 0;
        for (int i = 1; i < items.Count; i++)
        {
            if (items[i].Enabled && Equals(items[i].Value, current))
            {
                selected = i;
            }
        }

        NTPickerList.Item? picked = await NTPickerList.Pick(service, items, selected, nonBlocking, NTPictureSize(images)).ConfigureAwait(true);
        return picked is null ? value : picked.Value;
    }

    /// <summary>
    ///  The rows of the drop-down: the values without an image (index -1, or the empty key; for a tree node's index
    ///  also -2), then the images by index, or by key (only those that have one); without an image list, or with an
    ///  empty one, a hint in their place.
    /// </summary>
    internal static IReadOnlyList<NTPickerList.Item> NTItems(ITypeDescriptorContext? context, ImageList? images, bool byKey)
    {
        // The converter of the property names the values without an image: "(none)", or "(default)" where the
        // owner's image is used instead (a tree node).
        TypeConverter? converter = context?.PropertyDescriptor?.Converter;
        string Name(object value)
            => converter is ImageIndexConverter or ImageKeyConverter
                && converter.ConvertToString(context, CultureInfo.CurrentCulture, value) is { Length: > 0 } text
                    ? text
                    : SR.toStringNone;

        List<NTPickerList.Item> items = [];
        if (byKey)
        {
            items.Add(new NTPickerList.Item(Name(ImageList.Indexer.DefaultKey), ImageList.Indexer.DefaultKey));
        }
        else
        {
            items.Add(new NTPickerList.Item(Name(ImageList.Indexer.DefaultIndex), ImageList.Indexer.DefaultIndex));
            if (converter is TreeViewImageIndexConverter)
            {
                items.Add(new NTPickerList.Item(Name(ImageList.Indexer.NoneIndex), ImageList.Indexer.NoneIndex));
            }
        }

        int special = items.Count;
        if (images is null)
        {
            items.Add(new NTPickerList.Item(SR.NTImageIndexEditor_NoImageList, null, Enabled: false));
            return items;
        }

        int count = images.Images.Count;
        for (int i = 0; i < count; i++)
        {
            int index = i;
            string key = i < images.Images.Keys.Count ? images.Images.Keys[i] ?? "" : "";
            if (byKey && key.Length == 0)
            {
                continue;
            }

            items.Add(new NTPickerList.Item(
                byKey ? key : key.Length > 0 ? $"{index}   {key}" : index.ToString(CultureInfo.CurrentCulture),
                byKey ? key : index,
                (graphics, bounds) => images.Draw(graphics, bounds.X, bounds.Y, bounds.Width, bounds.Height, index)));
        }

        if (items.Count == special)
        {
            items.Add(new NTPickerList.Item(byKey && count > 0 ? SR.NTImageIndexEditor_NoKeys : SR.NTImageIndexEditor_NoImages, null, Enabled: false));
        }

        return items;
    }

    /// <summary>The size of the pictures of the drop-down: the image size of the list, between 16 and 32.</summary>
    internal static Size NTPictureSize(ImageList? images)
    {
        Size size = images?.ImageSize ?? new Size(16, 16);
        float scale = Math.Min(1f, 32f / Math.Max(size.Width, size.Height));
        return new Size(Math.Max(16, (int)(size.Width * scale)), Math.Max(16, (int)(size.Height * scale)));
    }

    /// <summary>The image list the index or key of <paramref name="context"/> refers to, or <see langword="null"/>.</summary>
    internal static ImageList? NTFindImageList(ITypeDescriptorContext? context)
    {
        if (context?.Instance is not { } instance || instance is object[])
        {
            return null;
        }

        // The property named by [RelatedImageList] ("ImageList", "TreeView.ImageList", "Owner.ImageList"...): the
        // path is walked here, and simply ends where an object of it is missing (a node that is in no tree yet).
        if (context.PropertyDescriptor?.Attributes[typeof(RelatedImageListAttribute)] is RelatedImageListAttribute { RelatedImageList: { } path })
        {
            object? current = instance;
            foreach (string name in path.Split('.'))
            {
                current = current is null ? null : TypeDescriptor.GetProperties(current)[name]?.GetValue(current);
            }

            if (current is ImageList related)
            {
                return related;
            }
        }

        // The object's own ImageList (a button, a label, a list view item, a column header).
        if (TypeDescriptor.GetProperties(instance)[nameof(ButtonBase.ImageList)]?.GetValue(instance) is ImageList own)
        {
            return own;
        }

        // The owner's: a tab page's tab control, a tree node's tree, a strip item's strip.
        return instance switch
        {
            TabPage { Parent: TabControl tabs } => tabs.ImageList,
            TreeNode { TreeView: { } tree } => tree.ImageList,
            ToolStripItem { Owner: { } strip } => strip.ImageList,
            _ => null,
        };
    }

    public override void PaintValue(PaintValueEventArgs e)
    {
        if (NTFindImageList(e.Context) is not { } images)
        {
            return;
        }

        int index = e.Value switch
        {
            int i => i,
            string { Length: > 0 } key => images.Images.IndexOfKey(key),
            _ => -1,
        };
        if (index >= 0 && index < images.Images.Count)
        {
            Rectangle bounds = Rectangle.Inflate(e.Bounds, -1, -1);
            images.Draw(e.Graphics, bounds.X, bounds.Y, bounds.Width, bounds.Height, index);
        }
    }
}

/// <summary>The image index editor under the name the image key of a tool strip item asks for.</summary>
internal sealed class ToolStripImageIndexEditor : ImageIndexEditor
{
}
