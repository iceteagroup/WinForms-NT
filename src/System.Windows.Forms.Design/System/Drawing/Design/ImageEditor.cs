// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Forms.Design;

namespace System.Drawing.Design;

/// <summary>
///  Edits an <see cref="Image"/> by choosing an image file in an Open dialog, and paints the image as the value's
///  picture in a property grid. Derived editors name other file types (<see cref="GetExtensions"/>,
///  <see cref="GetFileDialogDescription"/>) and load them (<see cref="LoadFromStream"/>). Cancel, and a file that
///  cannot be loaded (it is reported), keep the value. WinForms-NT: written for this assembly.
/// </summary>
public class ImageEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override bool GetPaintValueSupported(ITypeDescriptorContext? context) => true;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: true);

    // The stream stays with the image (an image may read from it later): it is not disposed.
    private Task<object?> NTEditValue(IServiceProvider provider, object? value, bool nonBlocking)
        => NTImageFile.Edit(provider, value, NTFilter(), LoadFromStream, keepStream: true, nonBlocking);

    /// <summary>The filter of the Open dialog: the description with the extensions, then all files.</summary>
    internal string NTFilter() => NTImageFile.Filter(GetFileDialogDescription(), GetExtensions());

    /// <summary>The name of the file types in the Open dialog's filter.</summary>
    protected virtual string GetFileDialogDescription() => SR.NTImageEditor_Images;

    /// <summary>The file extensions offered, without the dot.</summary>
    protected virtual string[] GetExtensions() => ["png", "bmp", "gif", "jpg", "jpeg", "ico", "tif", "tiff"];

    /// <summary>Loads the image of a file.</summary>
    protected virtual Image LoadFromStream(Stream stream) => Image.FromStream(stream);

    /// <summary>What the editor makes of a file's content (for tests).</summary>
    internal Image NTLoad(Stream stream) => LoadFromStream(stream);

    public override void PaintValue(PaintValueEventArgs e)
    {
        if (e.Value is Image image)
        {
            NTImageFile.Paint(e, image.Size, bounds => e.Graphics.DrawImage(image, bounds));
        }
    }
}

/// <summary>Edits a <see cref="Bitmap"/> by choosing a bitmap file. WinForms-NT: written for this assembly.</summary>
public class BitmapEditor : ImageEditor
{
    protected override string GetFileDialogDescription() => SR.NTImageEditor_Bitmaps;

    protected override string[] GetExtensions() => ["png", "bmp", "gif", "jpg", "jpeg", "ico"];

    protected override Image LoadFromStream(Stream stream) => new Bitmap(stream);
}

/// <summary>
///  Edits an <see cref="Icon"/> by choosing an icon file in an Open dialog, and paints the icon as the value's
///  picture in a property grid. Cancel, and a file that cannot be loaded, keep the value. WinForms-NT: written for
///  this assembly.
/// </summary>
public class IconEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override bool GetPaintValueSupported(ITypeDescriptorContext? context) => true;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: true);

    // An icon holds the data it was read from: the stream is disposed once the icon exists.
    private Task<object?> NTEditValue(IServiceProvider provider, object? value, bool nonBlocking)
        => NTImageFile.Edit(provider, value, NTFilter(), LoadFromStream, keepStream: false, nonBlocking);

    /// <summary>The filter of the Open dialog: the description with the extensions, then all files.</summary>
    internal string NTFilter() => NTImageFile.Filter(GetFileDialogDescription(), GetExtensions());

    /// <summary>The name of the file types in the Open dialog's filter.</summary>
    protected virtual string GetFileDialogDescription() => SR.NTImageEditor_Icons;

    /// <summary>The file extensions offered, without the dot.</summary>
    protected virtual string[] GetExtensions() => ["ico"];

    /// <summary>Loads the icon of a file.</summary>
    protected virtual Icon LoadFromStream(Stream stream) => new(stream);

    /// <summary>What the editor makes of a file's content (for tests).</summary>
    internal Icon NTLoad(Stream stream) => LoadFromStream(stream);

    public override void PaintValue(PaintValueEventArgs e)
    {
        if (e.Value is Icon icon)
        {
            NTImageFile.Paint(e, icon.Size, bounds => e.Graphics.DrawIcon(icon, bounds));
        }
    }
}

/// <summary>What the image and the icon editors share: the Open dialog, loading with the errors reported, the value's picture.</summary>
internal static class NTImageFile
{
    /// <summary>
    ///  Asks for a file and loads it with <paramref name="load"/>. Without an editor service nothing is shown, as
    ///  with the other editors; Cancel and a file that cannot be loaded return <paramref name="value"/>.
    /// </summary>
    public static async Task<object?> Edit(IServiceProvider provider, object? value, string filter, Func<Stream, object> load, bool keepStream, bool nonBlocking)
    {
        if (NTEditorUI.Service(provider) is null)
        {
            return value;
        }

        IWin32Window? owner = NTEditorUI.Owner(provider);
        using OpenFileDialog dialog = new() { Title = SR.NTImageEditor_OpenTitle, Filter = filter };
        if (await NTEditorAsync.ShowDialog(dialog, owner, nonBlocking).ConfigureAwait(true) != DialogResult.OK)
        {
            return value;
        }

        MemoryStream? stream = null;
        try
        {
            // The file is read into memory: it is not kept open, whatever the image does with its stream.
            stream = new MemoryStream(File.ReadAllBytes(dialog.FileName));
            object loaded = load(stream);
            if (!keepStream)
            {
                stream.Dispose();
            }

            return loaded;
        }
        catch (Exception ex) when (IsLoadError(ex))
        {
            stream?.Dispose();

            // Shown without blocking where the platform cannot block; the value stays either way.
            MessageBox.NTShowOrBegin(
                owner,
                string.Format(CultureInfo.CurrentCulture, SR.NTImageEditor_CannotLoad, dialog.FileName, ex.Message),
                dialog.Title,
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return value;
        }
    }

    /// <summary>What reading a file and decoding an image throw for a file that is missing, locked, damaged or of another kind.</summary>
    public static bool IsLoadError(Exception ex)
        => ex is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException
            or NotSupportedException or InvalidDataException or FormatException or ExternalException
            or InvalidOperationException or IndexOutOfRangeException or OverflowException;

    public static string Filter(string description, string[] extensions)
    {
        string patterns = string.Join(";", extensions.Select(extension => "*." + extension));
        return $"{description} ({patterns})|{patterns}|{SR.GenericFileFilter}";
    }

    /// <summary>Paints a picture of <paramref name="size"/> fitted into the value's rectangle, with a frame around the rectangle.</summary>
    public static void Paint(PaintValueEventArgs e, Size size, Action<Rectangle> draw)
    {
        Rectangle bounds = e.Bounds;
        if (size.Width > 0 && size.Height > 0 && bounds.Width > 2 && bounds.Height > 2)
        {
            Rectangle inner = Rectangle.Inflate(bounds, -1, -1);
            float scale = Math.Min((float)inner.Width / size.Width, (float)inner.Height / size.Height);
            int width = Math.Max(1, (int)(size.Width * scale));
            int height = Math.Max(1, (int)(size.Height * scale));
            draw(new Rectangle(inner.X + (inner.Width - width) / 2, inner.Y + (inner.Height - height) / 2, width, height));
        }

        using Pen frame = new(SystemColors.WindowFrame);
        e.Graphics.DrawRectangle(frame, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
    }
}
