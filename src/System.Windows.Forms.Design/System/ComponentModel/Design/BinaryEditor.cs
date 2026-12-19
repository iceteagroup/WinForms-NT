// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Design;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using System.Windows.Forms.Design;

namespace System.ComponentModel.Design;

/// <summary>
///  Edits binary data (a byte array, or a stream) in the Binary Editor: the bytes as a hexadecimal dump with their
///  characters, their count, and Import (the content of a file replaces them), Export (they are saved to a file) and
///  Clear. OK after a change returns a new array; Cancel, and OK without a change, return the value. For a stream
///  see <see cref="EditValue(ITypeDescriptorContext?, IServiceProvider, object?)"/>. WinForms-NT: written for this
///  assembly.
/// </summary>
public sealed class BinaryEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    /// <summary>
    ///  Edits a byte array or a readable stream. A stream that can seek is read and left at its position; changed
    ///  data comes back as a new <see cref="MemoryStream"/> where the property takes one (its type is
    ///  <see cref="Stream"/> or <see cref="MemoryStream"/>), else it is written into the stream given when that can
    ///  be written, else the stream is kept as it is. A stream that cannot seek is used up by reading it, so it is
    ///  only edited where the property takes a memory stream, which then replaces it in every case.
    /// </summary>
    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private static async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        Type? propertyType = context?.PropertyDescriptor?.PropertyType;
        bool takesMemoryStream = propertyType is null || propertyType.IsAssignableFrom(typeof(MemoryStream));
        byte[] bytes;
        switch (value)
        {
            case null:
                bytes = [];
                break;
            case byte[] array:
                bytes = array;
                break;
            case Stream { CanRead: true, CanSeek: true } stream:
                long position = stream.Position;
                stream.Position = 0;
                bytes = new byte[stream.Length];
                stream.ReadExactly(bytes);
                stream.Position = position;
                break;
            case Stream { CanRead: true } forwardOnly when takesMemoryStream:
                // Reading uses the stream up: a copy in memory takes its place, also when nothing is changed.
                MemoryStream copy = new();
                forwardOnly.CopyTo(copy);
                bytes = copy.ToArray();
                copy.Position = 0;
                value = copy;
                break;
            default:
                return value;
        }

        using BinaryDialog dialog = new(bytes);
        DialogResult result = await NTEditorAsync.ShowDialog(NTEditorUI.Service(provider), dialog, nonBlocking).ConfigureAwait(true);
        if (result != DialogResult.OK || ReferenceEquals(dialog.Bytes, bytes))
        {
            return value;
        }

        switch (value)
        {
            case Stream when takesMemoryStream:
                return new MemoryStream(dialog.Bytes);
            case Stream { CanWrite: true, CanSeek: true } stream:
                // The property wants its own kind of stream: the data goes into the one it has.
                stream.SetLength(0);
                stream.Write(dialog.Bytes);
                stream.Position = 0;
                return stream;
            case Stream:
                return value;
            default:
                return dialog.Bytes;
        }
    }
}

/// <summary>The Binary Editor dialog of <see cref="BinaryEditor"/>.</summary>
internal sealed class BinaryDialog : Form
{
    /// <summary>The dump shows this many bytes at most; the data is kept whole.</summary>
    internal const int DumpLimit = 64 * 1024;

    private readonly TextBox _dump;
    private readonly Label _size;
    private readonly Button _export;
    private readonly Button _clear;
    private readonly Font _fixedPitch;
    private byte[] _bytes = [];

    public BinaryDialog(byte[] bytes)
    {
        const int M = NTEditorUI.Margin;
        const int Gap = NTEditorUI.Gap;
        NTEditorUI.Dialog(this, SR.NTBinaryEditor_Title, new Size(640, 420), sizable: true);
        Size client = ClientSize;
        int bottom = client.Height - M - NTEditorUI.ButtonHeight;
        _size = NTEditorUI.Label("", M, M, client.Width - 2 * M);
        _size.Name = "size";
        _size.UseMnemonic = false;
        _size.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _fixedPitch = new Font(FontFamily.GenericMonospace, Font.SizeInPoints);
        _dump = new TextBox
        {
            Name = "dump",
            Multiline = true,
            ReadOnly = true,
            WordWrap = false,
            ScrollBars = ScrollBars.Both,
            BackColor = SystemColors.Window,
            Font = _fixedPitch,
            Bounds = new Rectangle(M, M + NTEditorUI.LabelHeight + 2, client.Width - 2 * M, bottom - Gap - (M + NTEditorUI.LabelHeight + 2)),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            AccessibleName = SR.NTBinaryEditor_Title,
        };
        int importWidth = NTEditorUI.ButtonWidthFor(SR.NTBinaryEditor_Import, 86);
        int exportWidth = NTEditorUI.ButtonWidthFor(SR.NTBinaryEditor_Export, 86);
        int clearWidth = NTEditorUI.ButtonWidthFor(SR.NTBinaryEditor_Clear, 70);
        Button import = NTEditorUI.Button("import", SR.NTBinaryEditor_Import, new Rectangle(M, bottom, importWidth, NTEditorUI.ButtonHeight), () => NTEditorAsync.Forget(Import()));
        _export = NTEditorUI.Button("export", SR.NTBinaryEditor_Export, new Rectangle(import.Right + 4, bottom, exportWidth, NTEditorUI.ButtonHeight), () => NTEditorAsync.Forget(Export()));
        _clear = NTEditorUI.Button("clear", SR.NTBinaryEditor_Clear, new Rectangle(_export.Right + 4, bottom, clearWidth, NTEditorUI.ButtonHeight), () => Bytes = []);
        import.Anchor = _export.Anchor = _clear.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        Controls.AddRange([_size, _dump, import, _export, _clear]);
        NTEditorUI.OkCancel(this);
        Bytes = bytes;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);

        // The dump has the focus first (it scrolls with the keyboard), without the selection a text box takes with it.
        _dump.Select(0, 0);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _fixedPitch.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>The data: the array given until Import or Clear replaces it.</summary>
    public byte[] Bytes
    {
        get => _bytes;
        internal set
        {
            _bytes = value;
            _dump.Text = Dump(value);
            _dump.Select(0, 0);
            _size.Text = value.Length > DumpLimit
                ? string.Format(CultureInfo.CurrentCulture, SR.NTBinaryEditor_SizeTruncated, value.Length, DumpLimit)
                : string.Format(CultureInfo.CurrentCulture, SR.NTBinaryEditor_Size, value.Length);
            _export.Enabled = _clear.Enabled = value.Length > 0;
        }
    }

    /// <summary>
    ///  The dump of <paramref name="bytes"/>: per line of 16 bytes the offset, the bytes in hexadecimal and their
    ///  printable ASCII characters (a dot for the others).
    /// </summary>
    internal static string Dump(byte[] bytes)
    {
        int count = Math.Min(bytes.Length, DumpLimit);
        StringBuilder text = new(count / 16 * 78 + 80);
        for (int offset = 0; offset < count; offset += 16)
        {
            text.Append(offset.ToString("X8", CultureInfo.InvariantCulture)).Append("  ");
            int line = Math.Min(16, count - offset);
            for (int i = 0; i < 16; i++)
            {
                text.Append(i < line ? bytes[offset + i].ToString("X2", CultureInfo.InvariantCulture) : "  ").Append(i == 7 ? "  " : " ");
            }

            text.Append(' ');
            for (int i = 0; i < line; i++)
            {
                byte value = bytes[offset + i];
                text.Append(value is >= 0x20 and < 0x7F ? (char)value : '.');
            }

            if (offset + 16 < count)
            {
                text.Append(Environment.NewLine);
            }
        }

        return text.ToString();
    }

    private async Task Import()
    {
        using OpenFileDialog dialog = new() { Title = SR.NTBinaryEditor_ImportTitle, Filter = SR.GenericFileFilter };
        DialogResult result = await NTEditorAsync.ShowDialog(dialog, this, nonBlocking: !Application.CanBlock).ConfigureAwait(true);

        // The dialog may have been closed while the Open dialog was up (the platform does not block).
        if (IsDisposed || result != DialogResult.OK)
        {
            return;
        }

        ImportFile(dialog.FileName);
    }

    /// <summary>The content of <paramref name="file"/> replaces the data; a file that cannot be read is reported.</summary>
    internal void ImportFile(string file)
    {
        try
        {
            Bytes = File.ReadAllBytes(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            MessageBox.NTShowOrBegin(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task Export()
    {
        using SaveFileDialog dialog = new() { Title = SR.NTBinaryEditor_ExportTitle, Filter = SR.GenericFileFilter };
        DialogResult result = await NTEditorAsync.ShowDialog(dialog, this, nonBlocking: !Application.CanBlock).ConfigureAwait(true);
        if (IsDisposed || result != DialogResult.OK)
        {
            return;
        }

        ExportFile(dialog.FileName);
    }

    /// <summary>Saves the data to <paramref name="file"/>; a file that cannot be written is reported.</summary>
    internal void ExportFile(string file)
    {
        try
        {
            File.WriteAllBytes(file, Bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            MessageBox.NTShowOrBegin(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
