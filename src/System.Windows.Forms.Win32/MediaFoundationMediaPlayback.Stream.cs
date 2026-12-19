// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>
///  Streams for the Media Foundation backend (docs/MEDIA.md, Streams): a COM <c>IStream</c> made by hand over the
///  <see cref="PlatformMediaStream"/> (read-only, seekable), turned into an <c>IMFByteStream</c> by
///  <c>MFCreateMFByteStreamOnStream</c> with its MIME type (<c>MF_BYTESTREAM_CONTENT_TYPE</c>), and opened with
///  <c>IMFMediaEngineEx::SetSourceFromByteStream</c>.
/// </summary>
internal sealed unsafe partial class MediaFoundationMediaPlayer
{
    private static readonly Guid s_iidStream = new("0000000c-0000-0000-C000-000000000046");
    private static readonly Guid s_iidSequentialStream = new("0c733a30-2a1c-11ce-ade5-00aa0044773d");
    private static readonly Guid s_iidAttributes = new("2cd2d921-c447-44a7-a13c-4adabfc247e3");
    private static readonly Guid s_byteStreamContentType = new("fc358289-3cb6-460c-a424-b6681260375a"); // MF_BYTESTREAM_CONTENT_TYPE

    private static nint s_streamVtable;

    /// <summary>Media Foundation reads streams (an IMFByteStream over a hand-made IStream).</summary>
    public bool CanOpenStream => true;

    /// <summary>Opens a stream through <c>SetSourceFromByteStream</c>.</summary>
    public void OpenStream(PlatformMediaStream stream)
    {
        _opened = false;
        _local = true;
        Volatile.Write(ref _frame, null);
        Volatile.Write(ref _tracks, Array.Empty<PlatformMediaTrack>());
        lock (_lock)
        {
            _position = TimeSpan.Zero;
            _duration = null;
        }

        string url = "winforms-nt-stream." + (stream.GuessExtension() ?? "mp4");
        string? contentType = stream.GuessContentType();
        Post(() =>
        {
            _generation++;
            if (_engine == 0 || _engineEx == 0)
            {
                _client.OnFailed(PlatformMediaFailure.NoBackend, _startupError ?? "WinForms-NT: Media Foundation's IMFMediaEngineEx is not available.");
                return;
            }

            nint comStream = CreateComStream(stream);
            nint byteStream;
            int hr = MFCreateMFByteStreamOnStream(comStream, &byteStream);
            Release(comStream);
            if (hr < 0)
            {
                _client.OnFailed(PlatformMediaFailure.Other, $"WinForms-NT (Media Foundation): the stream could not be wrapped (0x{hr:X8}).");
                return;
            }

            if (contentType is not null)
            {
                Guid iid = s_iidAttributes;
                nint attributes;
                if (((delegate* unmanaged<nint, Guid*, nint*, int>)Slot(byteStream, 0))(byteStream, &iid, &attributes) >= 0)
                {
                    Guid key = s_byteStreamContentType;
                    fixed (char* type = contentType)
                    {
                        ((delegate* unmanaged<nint, Guid*, char*, int>)Slot(attributes, 25))(attributes, &key, type); // SetString
                    }

                    Release(attributes);
                }
            }

            nint bstr = SysAllocString(url);
            hr = ((delegate* unmanaged<nint, nint, nint, int>)Slot(_engineEx, 45))(_engineEx, byteStream, bstr); // SetSourceFromByteStream
            SysFreeString(bstr);
            Release(byteStream);
            if (hr < 0)
            {
                _client.OnFailed(PlatformMediaFailure.UnsupportedFormat, $"WinForms-NT (Media Foundation): the stream could not be opened (0x{hr:X8}).");
            }
        });
    }

    // -----------------------------------------------------------------------------------------------------------------
    // IStream over a PlatformMediaStream: a vtable pointer, a reference count, a GCHandle to the state
    // -----------------------------------------------------------------------------------------------------------------

    private sealed class StreamState
    {
        public required PlatformMediaStream Stream;
        public long Position;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StreamObject
    {
        public nint Vtable;
        public int RefCount;
        public nint State;
    }

    private static nint CreateComStream(PlatformMediaStream stream)
    {
        if (s_streamVtable == 0)
        {
            nint* vtable = (nint*)NativeMemory.Alloc(14, (nuint)sizeof(nint));
            vtable[0] = (nint)(delegate* unmanaged<nint, Guid*, nint*, int>)&StreamQueryInterface;
            vtable[1] = (nint)(delegate* unmanaged<nint, uint>)&StreamAddRef;
            vtable[2] = (nint)(delegate* unmanaged<nint, uint>)&StreamRelease;
            vtable[3] = (nint)(delegate* unmanaged<nint, byte*, uint, uint*, int>)&StreamRead;
            vtable[4] = (nint)(delegate* unmanaged<nint, byte*, uint, uint*, int>)&StreamWrite;
            vtable[5] = (nint)(delegate* unmanaged<nint, long, uint, ulong*, int>)&StreamSeek;
            vtable[6] = (nint)(delegate* unmanaged<nint, ulong, int>)&StreamNotImplemented1;      // SetSize
            vtable[7] = (nint)(delegate* unmanaged<nint, nint, ulong, ulong*, ulong*, int>)&StreamCopyTo;
            vtable[8] = (nint)(delegate* unmanaged<nint, uint, int>)&StreamCommit;
            vtable[9] = (nint)(delegate* unmanaged<nint, int>)&StreamRevert;
            vtable[10] = (nint)(delegate* unmanaged<nint, ulong, ulong, uint, int>)&StreamLockRegion;
            vtable[11] = (nint)(delegate* unmanaged<nint, ulong, ulong, uint, int>)&StreamLockRegion; // UnlockRegion
            vtable[12] = (nint)(delegate* unmanaged<nint, byte*, uint, int>)&StreamStat;
            vtable[13] = (nint)(delegate* unmanaged<nint, nint*, int>)&StreamClone;
            s_streamVtable = (nint)vtable;
        }

        var obj = (StreamObject*)NativeMemory.AllocZeroed((nuint)sizeof(StreamObject));
        obj->Vtable = s_streamVtable;
        obj->RefCount = 1;
        obj->State = GCHandle.ToIntPtr(GCHandle.Alloc(new StreamState { Stream = stream }));
        return (nint)obj;
    }

    private static StreamState StateOf(nint self) => (StreamState)GCHandle.FromIntPtr(((StreamObject*)self)->State).Target!;

    [UnmanagedCallersOnly]
    private static int StreamQueryInterface(nint self, Guid* iid, nint* result)
    {
        if (*iid == s_iidUnknown || *iid == s_iidStream || *iid == s_iidSequentialStream)
        {
            Interlocked.Increment(ref ((StreamObject*)self)->RefCount);
            *result = self;
            return 0;
        }

        *result = 0;
        return unchecked((int)0x80004002);
    }

    [UnmanagedCallersOnly]
    private static uint StreamAddRef(nint self) => (uint)Interlocked.Increment(ref ((StreamObject*)self)->RefCount);

    [UnmanagedCallersOnly]
    private static uint StreamRelease(nint self)
    {
        int count = Interlocked.Decrement(ref ((StreamObject*)self)->RefCount);
        if (count == 0)
        {
            GCHandle.FromIntPtr(((StreamObject*)self)->State).Free();
            NativeMemory.Free((void*)self);
        }

        return (uint)Math.Max(0, count);
    }

    [UnmanagedCallersOnly]
    private static int StreamRead(nint self, byte* buffer, uint count, uint* read)
    {
        StreamState state = StateOf(self);
        int n;
        lock (state)
        {
            n = state.Stream.ReadAt(state.Position, new Span<byte>(buffer, (int)Math.Min(count, int.MaxValue)));
            if (n > 0)
            {
                state.Position += n;
            }
        }

        if (read != null)
        {
            *read = (uint)Math.Max(0, n);
        }

        // S_OK when all was read, S_FALSE at the end, STG_E_READFAULT on an error of the stream.
        return n < 0 ? unchecked((int)0x8003001E) : n < count ? 1 : 0;
    }

    [UnmanagedCallersOnly]
    private static int StreamWrite(nint self, byte* buffer, uint count, uint* written)
    {
        if (written != null)
        {
            *written = 0;
        }

        return unchecked((int)0x80030005); // STG_E_ACCESSDENIED: read-only
    }

    [UnmanagedCallersOnly]
    private static int StreamSeek(nint self, long move, uint origin, ulong* newPosition)
    {
        StreamState state = StateOf(self);
        lock (state)
        {
            long position = origin switch
            {
                0 => move,                           // STREAM_SEEK_SET
                1 => state.Position + move,          // STREAM_SEEK_CUR
                2 => state.Stream.Length + move,     // STREAM_SEEK_END
                _ => -1,
            };
            if (position < 0)
            {
                return unchecked((int)0x80030001); // STG_E_INVALIDFUNCTION
            }

            state.Position = position;
            if (newPosition != null)
            {
                *newPosition = (ulong)position;
            }
        }

        return 0;
    }

    [UnmanagedCallersOnly]
    private static int StreamNotImplemented1(nint self, ulong size) => unchecked((int)0x80004001); // E_NOTIMPL

    [UnmanagedCallersOnly]
    private static int StreamCopyTo(nint self, nint target, ulong count, ulong* read, ulong* written) => unchecked((int)0x80004001);

    [UnmanagedCallersOnly]
    private static int StreamCommit(nint self, uint flags) => 0;

    [UnmanagedCallersOnly]
    private static int StreamRevert(nint self) => 0;

    [UnmanagedCallersOnly]
    private static int StreamLockRegion(nint self, ulong offset, ulong count, uint type) => unchecked((int)0x80030001); // STG_E_INVALIDFUNCTION: no locking

    [UnmanagedCallersOnly]
    private static int StreamStat(nint self, byte* statstg, uint flag)
    {
        // STATSTG: pwcsName (no name: STATFLAG_NONAME semantics), type STGTY_STREAM at 8, cbSize at 16, grfMode at 48.
        new Span<byte>(statstg, 80).Clear();
        *(uint*)(statstg + 8) = 2;
        *(ulong*)(statstg + 16) = (ulong)StateOf(self).Stream.Length;
        return 0;
    }

    [UnmanagedCallersOnly]
    private static int StreamClone(nint self, nint* clone)
    {
        *clone = 0;
        return unchecked((int)0x80004001);
    }

    [LibraryImport("mfplat.dll")]
    private static partial int MFCreateMFByteStreamOnStream(nint stream, nint* byteStream);
}
