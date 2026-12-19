// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>
/// The system media controls of Windows (docs/MEDIA.md): <c>SystemMediaTransportControls</c> (the media overlay of
/// the volume flyout and the lock screen, the media keys of keyboards and headsets) for the player's window, through
/// <c>ISystemMediaTransportControlsInterop::GetForWindow</c>. WinRT through hand-written vtables, as the rest of the
/// backend (no CsWinRT): HSTRINGs from <c>WindowsCreateString</c>, the activation factories from
/// <c>RoGetActivationFactory</c>, the event handlers as COM objects made by hand (their interface IDs computed with
/// WinRT's parameterized-interface algorithm, <see cref="WinRTGuid"/>).
/// </summary>
internal sealed class Win32SystemMediaControls : IPlatformSystemMediaControls
{
    /// <inheritdoc/>
    public IPlatformMediaSession CreateSession(IPlatformMediaSessionClient client, IPlatformWindow? window)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10))
        {
            throw new PlatformNotSupportedException("SystemMediaTransportControls need Windows 10.");
        }

        nint hwnd = window?.NativeHandle ?? 0;
        if (hwnd == 0)
        {
            throw new InvalidOperationException("SystemMediaTransportControls need a window.");
        }

        return new SmtcSession(client, hwnd);
    }
}

/// <summary>The SystemMediaTransportControls of one window.</summary>
internal sealed unsafe partial class SmtcSession : IPlatformMediaSession
{
    private static readonly Guid s_iidInterop = new("ddb0472d-c911-4a1f-86d9-dc3d71a95f5a");
    private static readonly Guid s_iidControls = new("99fa3ff4-1742-42a6-902e-087d41f965ec");
    private static readonly Guid s_iidControls2 = new("ea98d2f6-7f3c-4af2-a586-72889808efb1");
    private static readonly Guid s_iidTimeline = new("5125316a-c3a2-475b-8507-93534dc88f15");
    private static readonly Guid s_iidMusic2 = new("00368462-97d3-44b9-b00f-008afcefaf18");
    private static readonly Guid s_iidStreamReferenceStatics = new("857309dc-3fbf-4e7d-986f-ef3b1a07a964");
    private static readonly Guid s_iidRandomAccessStream = new("905a0fe1-bc53-11df-8c49-001e4fc686da");
    private static readonly Guid s_iidUnknown = new("00000000-0000-0000-c000-000000000046");
    private static readonly Guid s_iidAgile = new("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90");

    /// <summary>TypedEventHandler&lt;SystemMediaTransportControls, SystemMediaTransportControlsButtonPressedEventArgs&gt;.</summary>
    internal static readonly Guid ButtonPressedHandlerIid = WinRTGuid.TypedEventHandler(
        "rc(Windows.Media.SystemMediaTransportControls;{99fa3ff4-1742-42a6-902e-087d41f965ec})",
        "rc(Windows.Media.SystemMediaTransportControlsButtonPressedEventArgs;{b7f47116-a56f-4dc8-9e11-92031f4a87c2})");

    /// <summary>TypedEventHandler&lt;SystemMediaTransportControls, PlaybackPositionChangeRequestedEventArgs&gt;.</summary>
    internal static readonly Guid PositionRequestedHandlerIid = WinRTGuid.TypedEventHandler(
        "rc(Windows.Media.SystemMediaTransportControls;{99fa3ff4-1742-42a6-902e-087d41f965ec})",
        "rc(Windows.Media.PlaybackPositionChangeRequestedEventArgs;{b4493f88-eb28-4961-9c14-335e44f3e125})");

    private static nint s_buttonVtable;
    private static nint s_positionVtable;

    private readonly IPlatformMediaSessionClient _client;
    private readonly GCHandle _self;
    private nint _controls;
    private nint _controls2;
    private nint _updater;
    private nint _buttonHandler;
    private nint _positionHandler;
    private long _buttonToken;
    private long _positionToken;
    private byte[]? _artwork;
    private bool _disposed;

    internal SmtcSession(IPlatformMediaSessionClient client, nint hwnd)
    {
        _client = client;
        _self = GCHandle.Alloc(this, GCHandleType.Weak);
        nint interop = ActivationFactory("Windows.Media.SystemMediaTransportControls", s_iidInterop);
        try
        {
            Guid iid = s_iidControls;
            nint controls;
            Check(((delegate* unmanaged<nint, nint, Guid*, nint*, int>)Slot(interop, 6))(interop, hwnd, &iid, &controls), "GetForWindow");
            _controls = controls;
        }
        finally
        {
            Release(interop);
        }

        Put(_controls, 11, true); // IsEnabled
        Put(_controls, 13, true); // IsPlayEnabled
        Put(_controls, 17, true); // IsPauseEnabled
        Put(_controls, 15, true); // IsStopEnabled

        _buttonHandler = CreateHandler(ref s_buttonVtable, (nint)(delegate* unmanaged<nint, nint, nint, int>)&OnButtonPressed, ButtonPressedHandlerIid);
        long token;
        Check(((delegate* unmanaged<nint, nint, long*, int>)Slot(_controls, 32))(_controls, _buttonHandler, &token), "add_ButtonPressed");
        _buttonToken = token;

        nint updater;
        Check(((delegate* unmanaged<nint, nint*, int>)Slot(_controls, 8))(_controls, &updater), "get_DisplayUpdater");
        _updater = updater;

        Guid iid2 = s_iidControls2;
        nint controls2;
        if (((delegate* unmanaged<nint, Guid*, nint*, int>)Slot(_controls, 0))(_controls, &iid2, &controls2) >= 0)
        {
            _controls2 = controls2;
            _positionHandler = CreateHandler(ref s_positionVtable, (nint)(delegate* unmanaged<nint, nint, nint, int>)&OnPositionRequested, PositionRequestedHandlerIid);
            if (((delegate* unmanaged<nint, nint, long*, int>)Slot(_controls2, 13))(_controls2, _positionHandler, &token) >= 0) // add_PlaybackPositionChangeRequested
            {
                _positionToken = token;
            }
        }
    }

    public void Update(PlatformMediaSessionState state)
    {
        if (_disposed)
        {
            return;
        }

        int status = state.Status switch
        {
            PlatformMediaPlaybackStatus.Playing => 3,
            PlatformMediaPlaybackStatus.Paused => 4,
            PlatformMediaPlaybackStatus.Stopped => 2,
            _ => 0,
        };
        ((delegate* unmanaged<nint, int, int>)Slot(_controls, 7))(_controls, status); // put_PlaybackStatus
        Put(_controls, 17, state.CanPause);       // IsPauseEnabled
        Put(_controls, 27, state.CanGoNext);      // IsNextEnabled
        Put(_controls, 25, state.CanGoPrevious);  // IsPreviousEnabled
        Put(_controls, 21, state.CanSeek);        // IsFastForwardEnabled
        Put(_controls, 23, state.CanSeek);        // IsRewindEnabled

        // The display: music (title, artist, album) or video (title, subtitle), the thumbnail.
        ((delegate* unmanaged<nint, int, int>)Slot(_updater, 7))(_updater, state.IsVideo ? 2 : 1); // put_Type
        if (state.IsVideo)
        {
            nint video;
            if (((delegate* unmanaged<nint, nint*, int>)Slot(_updater, 13))(_updater, &video) >= 0 && video != 0) // get_VideoProperties
            {
                PutString(video, 7, state.Title);   // put_Title
                PutString(video, 9, state.Artist);  // put_Subtitle
                Release(video);
            }
        }
        else
        {
            nint music;
            if (((delegate* unmanaged<nint, nint*, int>)Slot(_updater, 12))(_updater, &music) >= 0 && music != 0) // get_MusicProperties
            {
                PutString(music, 7, state.Title);    // put_Title
                PutString(music, 11, state.Artist);  // put_Artist
                Guid iid = s_iidMusic2;
                nint music2;
                if (((delegate* unmanaged<nint, Guid*, nint*, int>)Slot(music, 0))(music, &iid, &music2) >= 0)
                {
                    PutString(music2, 7, state.Album); // put_AlbumTitle
                    Release(music2);
                }

                Release(music);
            }
        }

        if (!ReferenceEquals(state.Artwork, _artwork))
        {
            _artwork = state.Artwork;
            SetThumbnail(state.Artwork);
        }

        ((delegate* unmanaged<nint, int>)Slot(_updater, 17))(_updater); // Update

        if (_controls2 != 0)
        {
            ((delegate* unmanaged<nint, double, int>)Slot(_controls2, 11))(_controls2, state.Rate > 0 ? state.Rate : 1); // put_PlaybackRate
            UpdateTimeline(state);
        }
    }

    private void UpdateTimeline(PlatformMediaSessionState state)
    {
        nint name = CreateString("Windows.Media.SystemMediaTransportControlsTimelineProperties");
        nint inspectable;
        int hr = RoActivateInstance(name, &inspectable);
        WindowsDeleteString(name);
        if (hr < 0)
        {
            return;
        }

        Guid iid = s_iidTimeline;
        nint timeline;
        hr = ((delegate* unmanaged<nint, Guid*, nint*, int>)Slot(inspectable, 0))(inspectable, &iid, &timeline);
        Release(inspectable);
        if (hr < 0)
        {
            return;
        }

        long end = (state.Duration ?? TimeSpan.Zero).Ticks;
        ((delegate* unmanaged<nint, long, int>)Slot(timeline, 7))(timeline, 0);                 // put_StartTime
        ((delegate* unmanaged<nint, long, int>)Slot(timeline, 9))(timeline, end);               // put_EndTime
        ((delegate* unmanaged<nint, long, int>)Slot(timeline, 11))(timeline, 0);                // put_MinSeekTime
        ((delegate* unmanaged<nint, long, int>)Slot(timeline, 13))(timeline, state.CanSeek ? end : 0); // put_MaxSeekTime
        ((delegate* unmanaged<nint, long, int>)Slot(timeline, 15))(timeline, state.Position.Ticks); // put_Position
        ((delegate* unmanaged<nint, nint, int>)Slot(_controls2, 12))(_controls2, timeline);     // UpdateTimelineProperties
        Release(timeline);
    }

    /// <summary>The thumbnail: the encoded image in a memory stream (SHCreateMemStream), as an IRandomAccessStream, as a stream reference.</summary>
    private void SetThumbnail(byte[]? artwork)
    {
        nint reference = 0;
        if (artwork is { Length: > 0 })
        {
            nint stream;
            fixed (byte* data = artwork)
            {
                stream = SHCreateMemStream(data, (uint)artwork.Length);
            }

            if (stream != 0)
            {
                Guid iid = s_iidRandomAccessStream;
                nint random;
                if (CreateRandomAccessStreamOverStream(stream, 0 /* BSOS_DEFAULT */, &iid, &random) >= 0)
                {
                    nint statics = ActivationFactory("Windows.Storage.Streams.RandomAccessStreamReference", s_iidStreamReferenceStatics, throwOnError: false);
                    if (statics != 0)
                    {
                        ((delegate* unmanaged<nint, nint, nint*, int>)Slot(statics, 8))(statics, random, &reference); // CreateFromStream
                        Release(statics);
                    }

                    Release(random);
                }

                Release(stream);
            }
        }

        ((delegate* unmanaged<nint, nint, int>)Slot(_updater, 11))(_updater, reference); // put_Thumbnail
        Release(reference);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_controls != 0)
        {
            ((delegate* unmanaged<nint, int, int>)Slot(_controls, 7))(_controls, 0); // Closed
            ((delegate* unmanaged<nint, int>)Slot(_updater, 16))(_updater); // ClearAll
            ((delegate* unmanaged<nint, int>)Slot(_updater, 17))(_updater);
            ((delegate* unmanaged<nint, long, int>)Slot(_controls, 33))(_controls, _buttonToken); // remove_ButtonPressed
            if (_controls2 != 0 && _positionToken != 0)
            {
                ((delegate* unmanaged<nint, long, int>)Slot(_controls2, 14))(_controls2, _positionToken);
            }

            Put(_controls, 11, false);
        }

        Release(_updater);
        Release(_controls2);
        Release(_controls);
        Release(_buttonHandler);
        Release(_positionHandler);
        _updater = _controls2 = _controls = _buttonHandler = _positionHandler = 0;
        _self.Free();
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Event handlers: COM objects (vtable, reference count, a weak handle to the session)
    // -----------------------------------------------------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    private struct HandlerObject
    {
        public nint Vtable;
        public int RefCount;
        public nint Session;
        public Guid Iid;
    }

    private nint CreateHandler(ref nint vtable, nint invoke, Guid iid)
    {
        if (vtable == 0)
        {
            nint* table = (nint*)NativeMemory.Alloc(4, (nuint)sizeof(nint));
            table[0] = (nint)(delegate* unmanaged<nint, Guid*, nint*, int>)&HandlerQueryInterface;
            table[1] = (nint)(delegate* unmanaged<nint, uint>)&HandlerAddRef;
            table[2] = (nint)(delegate* unmanaged<nint, uint>)&HandlerRelease;
            table[3] = invoke;
            vtable = (nint)table;
        }

        var obj = (HandlerObject*)NativeMemory.AllocZeroed((nuint)sizeof(HandlerObject));
        obj->Vtable = vtable;
        obj->RefCount = 1;
        obj->Session = GCHandle.ToIntPtr(_self);
        obj->Iid = iid;
        return (nint)obj;
    }

    [UnmanagedCallersOnly]
    private static int HandlerQueryInterface(nint self, Guid* iid, nint* result)
    {
        var obj = (HandlerObject*)self;
        if (*iid == s_iidUnknown || *iid == s_iidAgile || *iid == obj->Iid)
        {
            Interlocked.Increment(ref obj->RefCount);
            *result = self;
            return 0;
        }

        *result = 0;
        return unchecked((int)0x80004002);
    }

    [UnmanagedCallersOnly]
    private static uint HandlerAddRef(nint self) => (uint)Interlocked.Increment(ref ((HandlerObject*)self)->RefCount);

    [UnmanagedCallersOnly]
    private static uint HandlerRelease(nint self)
    {
        int count = Interlocked.Decrement(ref ((HandlerObject*)self)->RefCount);
        if (count == 0)
        {
            NativeMemory.Free((void*)self);
        }

        return (uint)Math.Max(0, count);
    }

    private static SmtcSession? SessionOf(nint self)
    {
        try
        {
            return GCHandle.FromIntPtr(((HandlerObject*)self)->Session).Target as SmtcSession;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    [UnmanagedCallersOnly]
    private static int OnButtonPressed(nint self, nint sender, nint args)
    {
        if (SessionOf(self) is not { _disposed: false } session)
        {
            return 0;
        }

        int button;
        if (((delegate* unmanaged<nint, int*, int>)Slot(args, 6))(args, &button) < 0) // get_Button
        {
            return 0;
        }

        // SystemMediaTransportControlsButton: Play, Pause, Stop, Record, FastForward, Rewind, Next, Previous.
        (PlatformMediaCommand command, TimeSpan offset)? action = button switch
        {
            0 => (PlatformMediaCommand.Play, TimeSpan.Zero),
            1 => (PlatformMediaCommand.Pause, TimeSpan.Zero),
            2 => (PlatformMediaCommand.Stop, TimeSpan.Zero),
            4 => (PlatformMediaCommand.SeekBy, TimeSpan.FromSeconds(10)),
            5 => (PlatformMediaCommand.SeekBy, TimeSpan.FromSeconds(-10)),
            6 => (PlatformMediaCommand.Next, TimeSpan.Zero),
            7 => (PlatformMediaCommand.Previous, TimeSpan.Zero),
            _ => null,
        };
        if (action is { } a)
        {
            session._client.OnCommand(a.command, a.offset);
        }

        return 0;
    }

    [UnmanagedCallersOnly]
    private static int OnPositionRequested(nint self, nint sender, nint args)
    {
        long position;
        if (SessionOf(self) is { _disposed: false } session
            && ((delegate* unmanaged<nint, long*, int>)Slot(args, 6))(args, &position) >= 0) // get_RequestedPlaybackPosition
        {
            session._client.OnCommand(PlatformMediaCommand.SeekTo, TimeSpan.FromTicks(Math.Max(0, position)));
        }

        return 0;
    }

    // -----------------------------------------------------------------------------------------------------------------
    // WinRT and COM helpers
    // -----------------------------------------------------------------------------------------------------------------

    private static nint Slot(nint obj, int slot) => (*(nint**)obj)[slot];

    private static void Release(nint obj)
    {
        if (obj != 0)
        {
            ((delegate* unmanaged<nint, uint>)Slot(obj, 2))(obj);
        }
    }

    private static void Check(int hr, string what)
    {
        if (hr < 0)
        {
            throw new COMException($"SystemMediaTransportControls: {what} failed (0x{hr:X8}).", hr);
        }
    }

    private static void Put(nint obj, int slot, bool value) => ((delegate* unmanaged<nint, byte, int>)Slot(obj, slot))(obj, value ? (byte)1 : (byte)0);

    private static void PutString(nint obj, int slot, string? value)
    {
        nint hstring = CreateString(value ?? string.Empty);
        ((delegate* unmanaged<nint, nint, int>)Slot(obj, slot))(obj, hstring);
        WindowsDeleteString(hstring);
    }

    private static nint CreateString(string value)
    {
        nint hstring;
        fixed (char* chars = value)
        {
            WindowsCreateString(chars, (uint)value.Length, &hstring);
        }

        return hstring;
    }

    private static nint ActivationFactory(string runtimeClass, Guid iid, bool throwOnError = true)
    {
        nint name = CreateString(runtimeClass);
        nint factory;
        int hr = RoGetActivationFactory(name, &iid, &factory);
        WindowsDeleteString(name);
        if (hr < 0)
        {
            if (throwOnError)
            {
                Check(hr, "RoGetActivationFactory(" + runtimeClass + ")");
            }

            return 0;
        }

        return factory;
    }

    [LibraryImport("combase.dll")]
    private static partial int WindowsCreateString(char* source, uint length, nint* hstring);

    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(nint hstring);

    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(nint activatableClassId, Guid* iid, nint* factory);

    [LibraryImport("combase.dll")]
    private static partial int RoActivateInstance(nint activatableClassId, nint* instance);

    [LibraryImport("shlwapi.dll")]
    private static partial nint SHCreateMemStream(byte* data, uint size);

    [LibraryImport("shcore.dll")]
    private static partial int CreateRandomAccessStreamOverStream(nint stream, int options, Guid* iid, nint* result);
}

/// <summary>
/// The interface IDs of WinRT's parameterized interfaces (such as <c>TypedEventHandler&lt;S, A&gt;</c>): a version 5
/// UUID of the SHA-1 of a fixed namespace and the type's signature (the algorithm of the WinRT type system).
/// </summary>
internal static class WinRTGuid
{
    private static readonly byte[] s_namespace = [0x11, 0xf4, 0x7a, 0xd5, 0x7b, 0x73, 0x42, 0xc0, 0xab, 0xae, 0x87, 0x8b, 0x1e, 0x16, 0xad, 0xee];

    /// <summary>The IID of <c>TypedEventHandler&lt;sender, args&gt;</c> from the signatures of its type arguments.</summary>
    internal static Guid TypedEventHandler(string senderSignature, string argsSignature)
        => Parameterized($"pinterface({{9de1c534-6ae1-11e0-84e1-18a905bcc53f}};{senderSignature};{argsSignature})");

    /// <summary>The IID of a parameterized interface from its signature.</summary>
    internal static Guid Parameterized(string signature)
    {
        byte[] data = [.. s_namespace, .. Encoding.UTF8.GetBytes(signature)];
        byte[] hash = SHA1.HashData(data);
        uint a = ((uint)hash[0] << 24) | ((uint)hash[1] << 16) | ((uint)hash[2] << 8) | hash[3];
        ushort b = (ushort)((hash[4] << 8) | hash[5]);
        ushort c = (ushort)((((hash[6] << 8) | hash[7]) & 0x0FFF) | 0x5000);
        byte d = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(a, b, c, d, hash[9], hash[10], hash[11], hash[12], hash[13], hash[14], hash[15]);
    }
}
