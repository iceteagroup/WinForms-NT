// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Windows.Forms.Platform.Win32.Interop;
using static System.Windows.Forms.Platform.Win32.Interop.Win32Const;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>HGLOBAL helpers (GMEM_MOVEABLE memory owned by whoever receives it).</summary>
internal static unsafe class HGlobal
{
    /// <summary>Allocates an HGLOBAL with a copy of <paramref name="bytes"/>, or 0.</summary>
    public static nint Create(ReadOnlySpan<byte> bytes)
    {
        nint memory = Kernel32.GlobalAlloc(GMEM_MOVEABLE, (nuint)Math.Max(1, bytes.Length));
        if (memory == 0)
        {
            return 0;
        }

        void* pointer = Kernel32.GlobalLock(memory);
        if (pointer is null)
        {
            Kernel32.GlobalFree(memory);
            return 0;
        }

        bytes.CopyTo(new Span<byte>(pointer, bytes.Length));
        Kernel32.GlobalUnlock(memory);
        return memory;
    }

    /// <summary>A copy of the content of an HGLOBAL, or <see langword="null"/>.</summary>
    public static byte[]? Read(nint memory)
    {
        if (memory == 0)
        {
            return null;
        }

        nuint size = Kernel32.GlobalSize(memory);
        void* pointer = Kernel32.GlobalLock(memory);
        if (pointer is null)
        {
            return null;
        }

        try
        {
            return new ReadOnlySpan<byte>(pointer, (int)Math.Min(size, int.MaxValue)).ToArray();
        }
        finally
        {
            Kernel32.GlobalUnlock(memory);
        }
    }
}

/// <summary>
///  The OLE data object of a <see cref="PlatformDataContent"/> (clipboard and drag source): it offers the formats of
///  <see cref="ClipboardFormats.GetFormats"/> as TYMED_HGLOBAL and encodes each format when it is first asked for.
/// </summary>
[GeneratedComClass]
internal sealed unsafe partial class Win32DataObject : IComDataObject
{
    private readonly List<(ushort Format, Func<byte[]> Encode)> _formats;
    private readonly Dictionary<ushort, byte[]> _encoded = [];

    public Win32DataObject(PlatformDataContent content, RegisteredFormats ids)
    {
        Content = content;
        _formats = ClipboardFormats.GetFormats(content, ids);
    }

    public PlatformDataContent Content { get; }

    internal ushort[] Formats => [.. _formats.Select(f => f.Format)];

    /// <summary>The bytes of a format, or <see langword="null"/> when the object does not have it.</summary>
    internal byte[]? GetBytes(ushort format)
    {
        if (_encoded.TryGetValue(format, out byte[]? bytes))
        {
            return bytes.Length > 0 ? bytes : null;
        }

        foreach ((ushort f, Func<byte[]> encode) in _formats)
        {
            if (f == format)
            {
                bytes = encode();
                _encoded[format] = bytes;
                return bytes.Length > 0 ? bytes : null;
            }
        }

        return null;
    }

    private int Check(FORMATETC* format)
    {
        if (format is null)
        {
            return E_INVALIDARG;
        }

        if (format->dwAspect != DVASPECT_CONTENT)
        {
            return DV_E_DVASPECT;
        }

        if ((format->tymed & TYMED_HGLOBAL) == 0)
        {
            return DV_E_TYMED;
        }

        foreach ((ushort f, _) in _formats)
        {
            if (f == format->cfFormat)
            {
                return S_OK;
            }
        }

        return DV_E_FORMATETC;
    }

    public int GetData(FORMATETC* format, STGMEDIUM* medium)
    {
        try
        {
            if (medium is null)
            {
                return E_INVALIDARG;
            }

            *medium = default;
            int hr = Check(format);
            if (hr != S_OK)
            {
                return hr;
            }

            byte[]? bytes = GetBytes(format->cfFormat);
            if (bytes is null)
            {
                return DV_E_FORMATETC;
            }

            nint memory = HGlobal.Create(bytes);
            if (memory == 0)
            {
                return E_OUTOFMEMORY;
            }

            // The receiver frees the HGLOBAL (pUnkForRelease = null).
            medium->tymed = TYMED_HGLOBAL;
            medium->unionmember = memory;
            medium->pUnkForRelease = 0;
            return S_OK;
        }
        catch (Exception ex)
        {
            Win32Platform.Report(ex);
            return E_UNEXPECTED;
        }
    }

    public int GetDataHere(FORMATETC* format, STGMEDIUM* medium) => E_NOTIMPL;

    public int QueryGetData(FORMATETC* format) => Check(format);

    public int GetCanonicalFormatEtc(FORMATETC* formatIn, FORMATETC* formatOut)
    {
        if (formatOut is null)
        {
            return E_INVALIDARG;
        }

        if (formatIn is not null)
        {
            *formatOut = *formatIn;
        }

        formatOut->ptd = 0;
        return DATA_S_SAMEFORMATETC;
    }

    public int SetData(FORMATETC* format, STGMEDIUM* medium, int release) => E_NOTIMPL;

    public int EnumFormatEtc(uint direction, nint* enumerator)
    {
        if (enumerator is null)
        {
            return E_INVALIDARG;
        }

        *enumerator = 0;
        if (direction != DATADIR_GET)
        {
            return E_NOTIMPL;
        }

        try
        {
            *enumerator = ComObjects.GetInterfacePointer<IEnumFORMATETC>(new Win32FormatEnumerator(Formats, 0));
            return S_OK;
        }
        catch (Exception ex)
        {
            Win32Platform.Report(ex);
            return E_UNEXPECTED;
        }
    }

    public int DAdvise(FORMATETC* format, uint advf, nint adviseSink, uint* connection) => OLE_E_ADVISENOTSUPPORTED;

    public int DUnadvise(uint connection) => OLE_E_ADVISENOTSUPPORTED;

    public int EnumDAdvise(nint* enumerator)
    {
        if (enumerator is not null)
        {
            *enumerator = 0;
        }

        return OLE_E_ADVISENOTSUPPORTED;
    }
}

/// <summary>IEnumFORMATETC over a list of TYMED_HGLOBAL formats.</summary>
[GeneratedComClass]
internal sealed unsafe partial class Win32FormatEnumerator : IEnumFORMATETC
{
    private readonly ushort[] _formats;
    private int _index;

    public Win32FormatEnumerator(ushort[] formats, int index)
    {
        _formats = formats;
        _index = index;
    }

    public int Next(uint count, FORMATETC* formats, uint* fetched)
    {
        if (formats is null || (fetched is null && count != 1))
        {
            return E_INVALIDARG;
        }

        uint n = 0;
        while (n < count && _index < _formats.Length)
        {
            formats[n] = new FORMATETC
            {
                cfFormat = _formats[_index++],
                ptd = 0,
                dwAspect = DVASPECT_CONTENT,
                lindex = -1,
                tymed = TYMED_HGLOBAL,
            };
            n++;
        }

        if (fetched is not null)
        {
            *fetched = n;
        }

        return n == count ? S_OK : S_FALSE;
    }

    public int Skip(uint count)
    {
        _index = (int)Math.Min(_formats.Length, _index + count);
        return _index < _formats.Length ? S_OK : S_FALSE;
    }

    public int Reset()
    {
        _index = 0;
        return S_OK;
    }

    public int Clone(nint* enumerator)
    {
        if (enumerator is null)
        {
            return E_INVALIDARG;
        }

        *enumerator = ComObjects.GetInterfacePointer<IEnumFORMATETC>(new Win32FormatEnumerator(_formats, _index));
        return S_OK;
    }
}

/// <summary>Reads formats from a native IDataObject pointer (raw vtable calls: GetData is slot 3, QueryGetData slot 5).</summary>
internal readonly unsafe struct OleDataObjectReader : IClipboardFormatSource
{
    private readonly nint _dataObject;

    public OleDataObjectReader(nint dataObject) => _dataObject = dataObject;

    public bool Has(ushort format)
    {
        if (_dataObject == 0)
        {
            return false;
        }

        FORMATETC etc = Format(format);
        var queryGetData = (delegate* unmanaged[Stdcall]<nint, FORMATETC*, int>)(*(void***)_dataObject)[5];
        return queryGetData(_dataObject, &etc) == S_OK;
    }

    public byte[]? Get(ushort format)
    {
        if (_dataObject == 0)
        {
            return null;
        }

        FORMATETC etc = Format(format);
        STGMEDIUM medium = default;
        var getData = (delegate* unmanaged[Stdcall]<nint, FORMATETC*, STGMEDIUM*, int>)(*(void***)_dataObject)[3];
        if (getData(_dataObject, &etc, &medium) != S_OK)
        {
            return null;
        }

        try
        {
            return medium.tymed == TYMED_HGLOBAL ? HGlobal.Read(medium.unionmember) : null;
        }
        finally
        {
            Ole32.ReleaseStgMedium(&medium);
        }
    }

    private static FORMATETC Format(ushort format) => new()
    {
        cfFormat = format,
        ptd = 0,
        dwAspect = DVASPECT_CONTENT,
        lindex = -1,
        tymed = TYMED_HGLOBAL,
    };

    public static void AddRef(nint unknown) => Marshal.AddRef(unknown);

    public static void Release(nint unknown)
    {
        if (unknown != 0)
        {
            Marshal.Release(unknown);
        }
    }
}
