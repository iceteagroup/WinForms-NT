// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Win32.Interop;
using static System.Windows.Forms.Platform.Win32.Interop.Win32Const;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>
///  The Windows clipboard. With OLE (the UI thread is an STA, <c>[STAThread]</c>) the content is a
///  <see cref="Win32DataObject"/> set with OleSetClipboard: formats are rendered when another application pastes them,
///  and OleFlushClipboard keeps them after the application exits. Without OLE, the classic clipboard API is used
///  (OpenClipboard/SetClipboardData with every format rendered at once). Reading goes through OleGetClipboard or
///  GetClipboardData. Formats: text, files, image (PNG, CF_DIBV5, CF_DIB), HTML, RTF (<see cref="ClipboardFormats"/>).
/// </summary>
internal sealed unsafe class Win32Clipboard : IPlatformClipboard
{
    private readonly Win32Platform _platform;
    private nint _published;        // the IDataObject* given to OleSetClipboard (AddRef'ed), for OleIsCurrentClipboard
    private uint _ownedSequence;    // GetClipboardSequenceNumber after a classic set or clear
    private uint _imageSequence = uint.MaxValue;
    private byte[]? _image;

    public Win32Clipboard(Win32Platform platform) => _platform = platform;

    private RegisteredFormats Ids => _platform.ClipboardFormatIds;

    public string? GetText() => Read(source => source.Get(CF_UNICODETEXT) is { } bytes ? ClipboardFormats.DecodeUnicodeText(bytes) : null);

    public bool ContainsText() => Has(CF_UNICODETEXT);

    public void SetText(string text) => SetContent(new PlatformDataContent { Text = text });

    public byte[]? GetImage()
    {
        // Decoding a DIB into PNG is not free: keep the result until the clipboard changes.
        uint sequence = User32.GetClipboardSequenceNumber();
        if (sequence != _imageSequence)
        {
            _image = Read(source => ClipboardFormats.ReadImage(source, Ids));
            _imageSequence = sequence;
        }

        return _image;
    }

    public void SetImage(byte[] png) => SetContent(new PlatformDataContent { Png = png });

    public IReadOnlyList<string>? GetFileDropList()
        => Read(source => source.Get(CF_HDROP) is { } bytes && ClipboardFormats.DecodeFileDrop(bytes) is { Length: > 0 } files ? files : null);

    public string? GetHtml() => Ids.Html == 0 ? null : Read(source => source.Get(Ids.Html) is { } bytes ? ClipboardFormats.DecodeUtf8(bytes) : null);

    public string? GetRtf() => Ids.Rtf == 0 ? null : Read(source => source.Get(Ids.Rtf) is { } bytes ? ClipboardFormats.DecodeAnsi(bytes) : null);

    public bool? IsOwnedByApplication
        => _published != 0 ? Ole32.OleIsCurrentClipboard(_published) == S_OK
            : _ownedSequence != 0 && User32.GetClipboardSequenceNumber() == _ownedSequence;

    public void Clear()
    {
        ReleasePublished();
        if (OpenClipboard())
        {
            User32.EmptyClipboard();
            User32.CloseClipboard();
            _ownedSequence = User32.GetClipboardSequenceNumber();
        }
    }

    public void SetContent(PlatformDataContent content)
    {
        ReleasePublished();
        _ownedSequence = 0;
        if (content.IsEmpty)
        {
            Clear();
            return;
        }

        if (_platform.OleInitialized)
        {
            nint dataObject = ComObjects.GetInterfacePointer<IComDataObject>(new Win32DataObject(content, Ids));
            int hr = S_FALSE;
            for (int attempt = 0; attempt < 5 && (hr = Ole32.OleSetClipboard(dataObject)) < 0; attempt++)
            {
                // CLIPBRD_E_CANT_OPEN: another application has the clipboard open.
                Thread.Sleep(10);
            }

            if (hr >= 0)
            {
                _published = dataObject;
                return;
            }

            OleDataObjectReader.Release(dataObject);
        }

        if (!OpenClipboard())
        {
            return;
        }

        try
        {
            User32.EmptyClipboard();
            foreach ((ushort format, Func<byte[]> encode) in ClipboardFormats.GetFormats(content, Ids))
            {
                byte[] bytes = encode();
                nint memory = bytes.Length > 0 ? HGlobal.Create(bytes) : 0;
                if (memory != 0 && User32.SetClipboardData(format, memory) == 0)
                {
                    // On success the system owns the memory; on failure it is still ours.
                    Kernel32.GlobalFree(memory);
                }
            }
        }
        finally
        {
            User32.CloseClipboard();
            _ownedSequence = User32.GetClipboardSequenceNumber();
        }
    }

    /// <summary>Keeps the published data on the clipboard after the application exits (OleFlushClipboard renders every format).</summary>
    internal void Flush()
    {
        if (_published != 0 && Ole32.OleIsCurrentClipboard(_published) == S_OK)
        {
            Ole32.OleFlushClipboard();
        }

        ReleasePublished();
    }

    private void ReleasePublished()
    {
        OleDataObjectReader.Release(_published);
        _published = 0;
    }

    private bool Has(ushort format)
    {
        if (_platform.OleInitialized)
        {
            return Read(source => source is OleDataObjectReader ole ? ole.Has(format) : source.Get(format) is not null);
        }

        return User32.IsClipboardFormatAvailable(format) != 0;
    }

    private T? Read<T>(Func<IClipboardFormatSource, T?> read)
    {
        if (_platform.OleInitialized)
        {
            nint dataObject;
            if (Ole32.OleGetClipboard(&dataObject) >= 0 && dataObject != 0)
            {
                try
                {
                    return read(new OleDataObjectReader(dataObject));
                }
                finally
                {
                    OleDataObjectReader.Release(dataObject);
                }
            }

            return default;
        }

        if (!OpenClipboard())
        {
            return default;
        }

        try
        {
            return read(new ClassicClipboardReader());
        }
        finally
        {
            User32.CloseClipboard();
        }
    }

    private bool OpenClipboard()
    {
        // Another application may have it open for a moment.
        for (int attempt = 0; attempt < 10; attempt++)
        {
            if (User32.OpenClipboard(_platform.HelperWindow) != 0)
            {
                return true;
            }

            Thread.Sleep(5);
        }

        return false;
    }

    /// <summary>Reads the open classic clipboard.</summary>
    private readonly struct ClassicClipboardReader : IClipboardFormatSource
    {
        public byte[]? Get(ushort format)
            => User32.IsClipboardFormatAvailable(format) != 0 ? HGlobal.Read(User32.GetClipboardData(format)) : null;
    }
}
