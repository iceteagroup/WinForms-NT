// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace System.Windows.Forms.Platform.Win32.Interop;

// The OLE interfaces the backend implements (source-generated COM: [GeneratedComInterface] builds the vtables in
// declaration order, after IUnknown). Every method keeps its HRESULT ([PreserveSig]) and uses blittable pointers, so
// the stubs do no marshalling. Interface pointers received from OLE are nint (they are only used through
// OleDataObjectReader's raw vtable calls, or passed back to OLE).

/// <summary>IDataObject (objidl.h). Slots after IUnknown: GetData 3, GetDataHere 4, QueryGetData 5, GetCanonicalFormatEtc 6, SetData 7, EnumFormatEtc 8, DAdvise 9, DUnadvise 10, EnumDAdvise 11.</summary>
[GeneratedComInterface]
[Guid("0000010E-0000-0000-C000-000000000046")]
internal unsafe partial interface IComDataObject
{
    [PreserveSig]
    int GetData(FORMATETC* format, STGMEDIUM* medium);

    [PreserveSig]
    int GetDataHere(FORMATETC* format, STGMEDIUM* medium);

    [PreserveSig]
    int QueryGetData(FORMATETC* format);

    [PreserveSig]
    int GetCanonicalFormatEtc(FORMATETC* formatIn, FORMATETC* formatOut);

    [PreserveSig]
    int SetData(FORMATETC* format, STGMEDIUM* medium, int release);

    [PreserveSig]
    int EnumFormatEtc(uint direction, nint* enumerator);

    [PreserveSig]
    int DAdvise(FORMATETC* format, uint advf, nint adviseSink, uint* connection);

    [PreserveSig]
    int DUnadvise(uint connection);

    [PreserveSig]
    int EnumDAdvise(nint* enumerator);
}

/// <summary>IEnumFORMATETC (objidl.h).</summary>
[GeneratedComInterface]
[Guid("00000103-0000-0000-C000-000000000046")]
internal unsafe partial interface IEnumFORMATETC
{
    [PreserveSig]
    int Next(uint count, FORMATETC* formats, uint* fetched);

    [PreserveSig]
    int Skip(uint count);

    [PreserveSig]
    int Reset();

    [PreserveSig]
    int Clone(nint* enumerator);
}

/// <summary>IDropSource (oleidl.h).</summary>
[GeneratedComInterface]
[Guid("00000121-0000-0000-C000-000000000046")]
internal partial interface IComDropSource
{
    [PreserveSig]
    int QueryContinueDrag(int escapePressed, uint keyState);

    [PreserveSig]
    int GiveFeedback(uint effect);
}

/// <summary>IDropTarget (oleidl.h). <c>POINTL</c> is passed by value (8 bytes), as in the C declaration.</summary>
[GeneratedComInterface]
[Guid("00000122-0000-0000-C000-000000000046")]
internal unsafe partial interface IComDropTarget
{
    [PreserveSig]
    int DragEnter(nint dataObject, uint keyState, POINTL point, uint* effect);

    [PreserveSig]
    int DragOver(uint keyState, POINTL point, uint* effect);

    [PreserveSig]
    int DragLeave();

    [PreserveSig]
    int Drop(nint dataObject, uint keyState, POINTL point, uint* effect);
}

/// <summary>Creates COM interface pointers for the managed implementations.</summary>
internal static class ComObjects
{
    private static readonly StrategyBasedComWrappers s_wrappers = new();

    /// <summary>Returns an AddRef'ed pointer to the <typeparamref name="T"/> interface of <paramref name="instance"/>.</summary>
    public static nint GetInterfacePointer<T>(object instance)
    {
        nint unknown = s_wrappers.GetOrCreateComInterfaceForObject(instance, CreateComInterfaceFlags.None);
        try
        {
            Guid iid = typeof(T).GUID;
            int hr = Marshal.QueryInterface(unknown, in iid, out nint pointer);
            Marshal.ThrowExceptionForHR(hr);
            return pointer;
        }
        finally
        {
            Marshal.Release(unknown);
        }
    }
}
