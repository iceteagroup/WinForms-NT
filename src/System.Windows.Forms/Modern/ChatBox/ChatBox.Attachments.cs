// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections.Specialized;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace System.Windows.Forms;

// The files that go with the next message: the add button, drop and paste (CanAttach), and the chips above the input.
public partial class ChatBox
{
    private readonly Dictionary<ChatBoxAttachmentPart, ChatBoxAttachmentChip> _chips = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<ChatBoxAttachmentPart> _watched = new(ReferenceEqualityComparer.Instance);
    private int _attachmentUpdate;

    private bool AttachmentsReady => Attachments.All(a => a.IsReady);

    private bool AcceptsFiles => CanAttach && !IsReadOnly && Enabled;

    private void AttachmentsChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        // Progress and errors arrive from any thread.
        foreach (ChatBoxAttachmentPart gone in _watched.Where(a => !Attachments.Contains(a)).ToArray())
        {
            _watched.Remove(gone);
            gone.PropertyChanged -= AttachmentChanged;
        }

        foreach (ChatBoxAttachmentPart file in Attachments)
        {
            if (_watched.Add(file))
            {
                file.PropertyChanged += AttachmentChanged;
            }
        }

        UpdateAttachments();
    }

    private void AttachmentChanged(object sender, PropertyChangedEventArgs e)
    {
        if (!IsHandleCreated || Interlocked.Exchange(ref _attachmentUpdate, 1) != 0)
        {
            // Without a window the chips are brought up to date when there is one.
            return;
        }

        try
        {
            BeginInvoke(() =>
            {
                Volatile.Write(ref _attachmentUpdate, 0);
                UpdateAttachments();
            });
        }
        catch (InvalidOperationException)
        {
            // The window was closed meanwhile.
            Volatile.Write(ref _attachmentUpdate, 0);
        }
    }

    private void UpdateAttachments()
    {
        foreach (ChatBoxAttachmentPart gone in _chips.Keys.Where(a => !Attachments.Contains(a)).ToArray())
        {
            ChatBoxAttachmentChip chip = _chips[gone];
            _chips.Remove(gone);
            Controls.Remove(chip);
            chip.Dispose();
        }

        // The chips that stay are kept, with the keyboard focus.
        foreach (ChatBoxAttachmentPart file in Attachments)
        {
            if (!_chips.TryGetValue(file, out ChatBoxAttachmentChip chip))
            {
                _chips[file] = chip = new ChatBoxAttachmentChip(this, file, () => RemoveAttachment(file));
                Controls.Add(chip);
            }

            chip.UpdateFile();
        }

        UpdateInput();
    }

    private IEnumerable<ChatBoxAttachmentChip> Chips => Attachments.Distinct().Where(_chips.ContainsKey).Select(a => _chips[a]);

    /// <summary>The chip of a pending attachment, or null.</summary>
    internal ChatBoxAttachmentChip ChipOf(ChatBoxAttachmentPart file) => _chips.GetValueOrDefault(file);

    private void RemoveAttachment(ChatBoxAttachmentPart file)
    {
        Attachments.Remove(file);
        FocusInput();
    }

    // -----------------------------------------------------------------------------------------------------
    // The add button
    // -----------------------------------------------------------------------------------------------------

    private void AttachClick(object sender, EventArgs e)
    {
        var dialog = new OpenFileDialog { Multiselect = true, CheckFileExists = true };
        string[] extensions = NormalizedExtensions();
        if (extensions.Length > 0)
        {
            dialog.Filter = ControlText.Get("ChatBoxAttachFilter", null).Replace('|', ' ') + "|" + string.Join(";", extensions.Select(x => "*" + x));
        }

        // Where the platform cannot block, the files are added when the dialog has closed.
        dialog.NTShowDialogOrBegin(FindForm(), result =>
        {
            using (dialog)
            {
                if (result == DialogResult.OK && !IsDisposed)
                {
                    AttachFiles(dialog.FileNames, ChatBoxAttachmentSource.Picker);
                    FocusInput();
                }
            }
        });
    }

    private string[] NormalizedExtensions() =>
        (AllowedExtensions ?? []).Select(x => x?.Trim().TrimStart('*')).Where(x => !string.IsNullOrEmpty(x)).Select(x => x[0] == '.' ? x : "." + x).ToArray();

    /// <summary>Adds files as the user does. Returns how many were added.</summary>
    internal int AttachFiles(IEnumerable<string> paths, ChatBoxAttachmentSource source)
    {
        int added = 0;
        foreach (string path in paths ?? [])
        {
            if (string.IsNullOrEmpty(path) || Directory.Exists(path))
            {
                continue;
            }

            ChatBoxAttachmentPart file;
            try
            {
                file = ChatBoxAttachmentPart.FromFile(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // It is gone, or is not a file.
                continue;
            }

            added += Attach(file, source) ? 1 : 0;
        }

        return added;
    }

    private bool Attach(ChatBoxAttachmentPart file, ChatBoxAttachmentSource source)
    {
        string[] extensions = NormalizedExtensions();
        var e = new ChatBoxAttachmentAddingEventArgs(file, source)
        {
            Cancel = extensions.Length > 0 && !extensions.Contains(Path.GetExtension(file.Name), StringComparer.OrdinalIgnoreCase),
        };
        OnAttachmentAdding(e);
        if (e.Cancel)
        {
            return false;
        }

        Attachments.Add(file);
        if (file.Image is null && ChatBoxThumbnail.IsPicture(file.Name))
        {
            LoadThumbnail(file);
        }

        return true;
    }

    private static async void LoadThumbnail(ChatBoxAttachmentPart file)
    {
        // Large pictures take a while to decode.
        Image image = await Task.Run(() => ChatBoxThumbnail.Load(file));
        file.Image ??= image;
    }

    // -----------------------------------------------------------------------------------------------------
    // Drop. The parts of the chat take nothing themselves: what is over them is over the chat.
    // -----------------------------------------------------------------------------------------------------

    /// <inheritdoc/>
    protected override void OnDragEnter(DragEventArgs drgevent)
    {
        base.OnDragEnter(drgevent);
        DragFiles(drgevent);
    }

    /// <inheritdoc/>
    protected override void OnDragOver(DragEventArgs drgevent)
    {
        base.OnDragOver(drgevent);
        DragFiles(drgevent);
    }

    /// <inheritdoc/>
    protected override void OnDragLeave(EventArgs e)
    {
        base.OnDragLeave(e);
        ShowDropHint(false);
    }

    /// <inheritdoc/>
    protected override void OnDragDrop(DragEventArgs drgevent)
    {
        base.OnDragDrop(drgevent);
        if (DragFiles(drgevent))
        {
            ShowDropHint(false);
            AttachFiles(drgevent.Data.GetData(DataFormats.FileDrop) as string[], ChatBoxAttachmentSource.Drop);
            FocusInput();
        }
    }

    private bool DragFiles(DragEventArgs e)
    {
        if (!AcceptsFiles || e.Data?.GetDataPresent(DataFormats.FileDrop) != true)
        {
            return false;
        }

        e.Effect = DragDropEffects.Copy;
        ShowDropHint(true);
        return true;
    }

    // -----------------------------------------------------------------------------------------------------
    // Paste: files, or a picture without text (a table of a spreadsheet has both, and is pasted as text).
    // -----------------------------------------------------------------------------------------------------

    private bool HasFilesToPaste()
    {
        try
        {
            return AcceptsFiles && (Clipboard.ContainsFileDropList() || (Clipboard.ContainsImage() && !Clipboard.ContainsText()));
        }
        catch (Runtime.InteropServices.ExternalException)
        {
            // Another application holds the clipboard.
            return false;
        }
    }

    /// <summary>Attaches what is on the clipboard. Returns false when it is text, for the input.</summary>
    internal bool PasteFiles()
    {
        if (!HasFilesToPaste())
        {
            return false;
        }

        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                AttachFiles(Clipboard.GetFileDropList().Cast<string>().ToArray(), ChatBoxAttachmentSource.Paste);
            }
            else if (Clipboard.GetImage() is { } image)
            {
                using (image)
                {
                    using var stream = new MemoryStream();
                    image.Save(stream, ImageFormat.Png);
                    Attach(ChatBoxAttachmentPart.FromBytes(ControlText.Get("ChatBoxPastedImage", null), stream.ToArray()), ChatBoxAttachmentSource.Paste);
                }
            }
        }
        catch (Runtime.InteropServices.ExternalException)
        {
            // Another application holds the clipboard: nothing is pasted, as with text.
        }

        return true;
    }
}

/// <summary>The pictures of attached files, made small enough to keep.</summary>
internal static class ChatBoxThumbnail
{
    private const int Size = 960;
    private const long LargestFile = 64L * 1024 * 1024;

    internal static bool IsPicture(string name) => Path.GetExtension(name).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp";

    /// <summary>Decodes the picture, on any thread. Returns null when it is not one.</summary>
    internal static Image Load(ChatBoxAttachmentPart file)
    {
        try
        {
            if (file.Length > LargestFile)
            {
                return null;
            }

            using var content = new MemoryStream();
            using (Stream stream = file.OpenRead())
            {
                stream.CopyTo(content);
            }

            content.Position = 0;
            using Image picture = Image.FromStream(content);
            double scale = Math.Min(1, Size / (double)Math.Max(picture.Width, picture.Height));
            var image = new Bitmap(Math.Max(1, (int)Math.Round(picture.Width * scale)), Math.Max(1, (int)Math.Round(picture.Height * scale)), PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(image))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(picture, new Rectangle(0, 0, image.Width, image.Height));
            }

            image.RotateFlip(JpegRotation(content.GetBuffer().AsSpan(0, (int)content.Length)));
            return image;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FormatException or ArgumentException
            or InvalidOperationException or OverflowException or OutOfMemoryException or Runtime.InteropServices.ExternalException)
        {
            // Not a picture, or a broken one: it is shown as a file.
            return null;
        }
    }

    /// <summary>How a camera held the picture: the orientation of the EXIF data of a JPEG file (3, 6 or 8).</summary>
    internal static RotateFlipType JpegRotation(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
        {
            return RotateFlipType.RotateNoneFlipNone;
        }

        int at = 2;
        while (at + 4 <= data.Length && data[at] == 0xFF && data[at + 1] != 0xDA)
        {
            int length = (data[at + 2] << 8) | data[at + 3];
            if (length < 2 || at + 2 + length > data.Length)
            {
                break;
            }

            ReadOnlySpan<byte> segment = data.Slice(at + 4, length - 2);
            if (data[at + 1] == 0xE1 && segment.Length > 14 && segment.StartsWith("Exif\0\0"u8))
            {
                return Orientation(segment[6..]) switch { 3 => RotateFlipType.Rotate180FlipNone, 6 => RotateFlipType.Rotate90FlipNone, 8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone };
            }

            at += 2 + length;
        }

        return RotateFlipType.RotateNoneFlipNone;
    }

    private static int Orientation(ReadOnlySpan<byte> tiff)
    {
        bool little = tiff[0] == 'I';
        uint directory = Number(tiff, 4, 4, little);
        if (directory > (uint)tiff.Length - 2)
        {
            return 1;
        }

        int count = (int)Number(tiff, (int)directory, 2, little);
        for (int i = 0; i < count; i++)
        {
            int entry = (int)directory + 2 + (i * 12);
            if (entry + 12 > tiff.Length)
            {
                break;
            }

            if (Number(tiff, entry, 2, little) == 0x0112)
            {
                return (int)Number(tiff, entry + 8, 2, little);
            }
        }

        return 1;
    }

    private static uint Number(ReadOnlySpan<byte> data, int at, int size, bool little)
    {
        uint value = 0;
        for (int i = 0; i < size; i++)
        {
            value = (value << 8) | data[little ? at + size - 1 - i : at + i];
        }

        return value;
    }
}
