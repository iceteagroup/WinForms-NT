// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>
///  Tracks and timed text of the Media Foundation backend (docs/MEDIA.md, Captions and Tracks): the in-band text
///  tracks of the media through <c>IMFTimedText</c> (a service of the Media Engine), whose cues WinForms-NT draws, and
///  the audio and video streams through <c>IMFMediaEngineEx</c> (stream attributes and selection). COM through
///  hand-written vtables, as the rest of the backend.
/// </summary>
internal sealed unsafe partial class MediaFoundationMediaPlayer
{
    private static readonly Guid s_iidGetService = new("fa993888-4383-415a-a930-dd472a8cf6f7");
    private static readonly Guid s_serviceTimedText = new("805ea411-92e0-4e59-9b6e-5c7d7915e64f");   // MF_MEDIA_ENGINE_TIMEDTEXT
    private static readonly Guid s_iidTimedText = new("1f2a94c9-a3df-430d-9d0f-acd85ddc29af");
    private static readonly Guid s_iidTimedTextNotify = new("df6b87b6-ce12-45db-aba7-432fe054e57d");
    private static readonly Guid s_sdLanguage = new("00af2180-bdc2-423c-abca-f503593bc121");         // MF_SD_LANGUAGE
    private static readonly Guid s_sdStreamName = new("4f1b099d-d314-41e5-a781-7fefaa4c501f");       // MF_SD_STREAM_NAME
    private static readonly Guid s_mtMajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");        // MF_MT_MAJOR_TYPE
    private static readonly Guid s_majorAudio = new("73647561-0000-0010-8000-00AA00389B71");          // MFMediaType_Audio
    private static readonly Guid s_majorVideo = new("73646976-0000-0010-8000-00AA00389B71");          // MFMediaType_Video

    private static nint s_textNotifyVtable;

    // Engine thread only.
    private nint _timedText;
    private nint _textNotify;
    private readonly List<uint> _audioStreams = new();
    private readonly List<uint> _videoStreams = new();

    private IReadOnlyList<PlatformMediaTrack> _tracks = Array.Empty<PlatformMediaTrack>();
    private volatile int _selectedTextId = -1;

    /// <summary>The audio and video streams and the text tracks (read on the engine thread when the media loads and after a selection).</summary>
    public IReadOnlyList<PlatformMediaTrack> Tracks => Volatile.Read(ref _tracks);

    /// <summary>Selects an audio or video stream (<c>SetStreamSelection</c>, <c>ApplyStreamSelections</c>) or a text track (<c>IMFTimedText::SelectTrack</c>).</summary>
    public void SelectTrack(PlatformMediaTrackKind kind, string? id)
    {
        int index = id is not null && int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int i) ? i : -1;
        Post(() =>
        {
            if (kind == PlatformMediaTrackKind.Text)
            {
                SelectText(index);
            }
            else if (_engineEx != 0 && index >= 0)
            {
                List<uint> streams = kind == PlatformMediaTrackKind.Audio ? _audioStreams : _videoStreams;
                if (index < streams.Count)
                {
                    for (int s = 0; s < streams.Count; s++)
                    {
                        ((delegate* unmanaged<nint, uint, int, int>)Slot(_engineEx, 57))(_engineEx, streams[s], s == index ? 1 : 0); // SetStreamSelection
                    }

                    ((delegate* unmanaged<nint, int>)Slot(_engineEx, 58))(_engineEx); // ApplyStreamSelections
                }
            }

            ReadTracks();
            _client.OnTracksChanged();
        });
    }

    /// <summary>Gets <c>IMFTimedText</c> from the engine, registers for its notifications and enables in-band text.</summary>
    private void CreateTimedText()
    {
        Guid iid = s_iidGetService;
        nint getService;
        if (((delegate* unmanaged<nint, Guid*, nint*, int>)Slot(_engine, 0))(_engine, &iid, &getService) < 0)
        {
            return;
        }

        Guid service = s_serviceTimedText, textIid = s_iidTimedText;
        nint timedText;
        int hr = ((delegate* unmanaged<nint, Guid*, Guid*, nint*, int>)Slot(getService, 3))(getService, &service, &textIid, &timedText); // GetService
        Release(getService);
        if (hr < 0)
        {
            return;
        }

        _timedText = timedText;
        _textNotify = CreateTextNotify();
        ((delegate* unmanaged<nint, nint, int>)Slot(_timedText, 3))(_timedText, _textNotify); // RegisterNotifications
        ((delegate* unmanaged<nint, int, int>)Slot(_timedText, 15))(_timedText, 1); // SetInBandEnabled
    }

    private void ReleaseTimedText()
    {
        Release(_timedText);
        Release(_textNotify);
        _timedText = _textNotify = 0;
    }

    private void SelectText(int trackId)
    {
        _selectedTextId = trackId;
        if (_timedText == 0)
        {
            return;
        }

        nint list;
        if (((delegate* unmanaged<nint, nint*, int>)Slot(_timedText, 13))(_timedText, &list) < 0 || list == 0) // GetTextTracks
        {
            return;
        }

        uint count = ((delegate* unmanaged<nint, uint>)Slot(list, 3))(list); // GetLength
        for (uint t = 0; t < count; t++)
        {
            nint track;
            if (((delegate* unmanaged<nint, uint, nint*, int>)Slot(list, 4))(list, t, &track) >= 0 && track != 0) // GetTrack
            {
                uint id = ((delegate* unmanaged<nint, uint>)Slot(track, 3))(track); // GetId
                ((delegate* unmanaged<nint, uint, int, int>)Slot(_timedText, 4))(_timedText, id, (int)id == trackId ? 1 : 0); // SelectTrack
                Release(track);
            }
        }

        Release(list);
    }

    /// <summary>Reads the streams and the text tracks into <see cref="Tracks"/> (engine thread).</summary>
    private void ReadTracks()
    {
        var tracks = new List<PlatformMediaTrack>();
        _audioStreams.Clear();
        _videoStreams.Clear();
        if (_engineEx != 0)
        {
            uint count = 0;
            ((delegate* unmanaged<nint, uint*, int>)Slot(_engineEx, 54))(_engineEx, &count); // GetNumberOfStreams
            for (uint s = 0; s < count; s++)
            {
                Guid major = StreamGuid(s, s_mtMajorType);
                if (major != s_majorAudio && major != s_majorVideo)
                {
                    continue;
                }

                int selected = 0;
                ((delegate* unmanaged<nint, uint, int*, int>)Slot(_engineEx, 56))(_engineEx, s, &selected); // GetStreamSelection
                bool audio = major == s_majorAudio;
                List<uint> streams = audio ? _audioStreams : _videoStreams;
                tracks.Add(new PlatformMediaTrack(streams.Count.ToString(CultureInfo.InvariantCulture), audio ? PlatformMediaTrackKind.Audio : PlatformMediaTrackKind.Video,
                    StreamString(s, s_sdLanguage), StreamString(s, s_sdStreamName), selected != 0));
                streams.Add(s);
            }
        }

        if (_timedText != 0)
        {
            nint list;
            if (((delegate* unmanaged<nint, nint*, int>)Slot(_timedText, 13))(_timedText, &list) >= 0 && list != 0) // GetTextTracks
            {
                uint count = ((delegate* unmanaged<nint, uint>)Slot(list, 3))(list);
                for (uint t = 0; t < count; t++)
                {
                    nint track;
                    if (((delegate* unmanaged<nint, uint, nint*, int>)Slot(list, 4))(list, t, &track) < 0 || track == 0)
                    {
                        continue;
                    }

                    uint id = ((delegate* unmanaged<nint, uint>)Slot(track, 3))(track); // GetId
                    string? label = TakeString(track, 4); // GetLabel
                    string? language = TakeString(track, 6); // GetLanguage
                    tracks.Add(new PlatformMediaTrack(id.ToString(CultureInfo.InvariantCulture), PlatformMediaTrackKind.Text, language, label, (int)id == _selectedTextId));
                    Release(track);
                }

                Release(list);
            }
        }

        Volatile.Write(ref _tracks, tracks);
    }

    /// <summary>A string returned through an <c>LPWSTR*</c> out parameter (CoTaskMemAlloc'd) by a method of <paramref name="obj"/>.</summary>
    private static string? TakeString(nint obj, int slot)
    {
        nint text = 0;
        if (((delegate* unmanaged<nint, nint*, int>)Slot(obj, slot))(obj, &text) < 0 || text == 0)
        {
            return null;
        }

        string? result = Marshal.PtrToStringUni(text);
        Marshal.FreeCoTaskMem(text);
        return string.IsNullOrEmpty(result) ? null : result;
    }

    /// <summary>A string attribute of a stream (<c>GetStreamAttribute</c>, a VT_LPWSTR PROPVARIANT).</summary>
    private string? StreamString(uint stream, Guid key)
    {
        PropVariant value = default;
        if (((delegate* unmanaged<nint, uint, Guid*, PropVariant*, int>)Slot(_engineEx, 55))(_engineEx, stream, &key, &value) < 0)
        {
            return null;
        }

        string? result = value.Type == 31 /* VT_LPWSTR */ && value.Pointer != 0 ? Marshal.PtrToStringUni(value.Pointer) : null;
        PropVariantClear(&value);
        return string.IsNullOrEmpty(result) ? null : result;
    }

    /// <summary>A GUID attribute of a stream (VT_CLSID).</summary>
    private Guid StreamGuid(uint stream, Guid key)
    {
        PropVariant value = default;
        if (((delegate* unmanaged<nint, uint, Guid*, PropVariant*, int>)Slot(_engineEx, 55))(_engineEx, stream, &key, &value) < 0)
        {
            return Guid.Empty;
        }

        Guid result = value.Type == 72 /* VT_CLSID */ && value.Pointer != 0 ? *(Guid*)value.Pointer : Guid.Empty;
        PropVariantClear(&value);
        return result;
    }

    /// <summary>A cue became active: its lines are reported as timed text (Media Foundation's threads).</summary>
    private void OnCue(int cueEvent, double currentTime, nint cue)
    {
        int selected = _selectedTextId;
        if (selected < 0)
        {
            return;
        }

        if (cueEvent == 2 /* MF_TIMED_TEXT_CUE_EVENT_CLEAR */ || cue == 0)
        {
            _client.OnTimedText(selected.ToString(CultureInfo.InvariantCulture), TimeSpan.FromSeconds(Math.Max(0, currentTime)), null, string.Empty);
            return;
        }

        if (cueEvent != 0 /* ACTIVE */)
        {
            return;
        }

        uint trackId = ((delegate* unmanaged<nint, uint>)Slot(cue, 8))(cue); // GetTrackId
        if ((int)trackId != selected)
        {
            return;
        }

        double start = ((delegate* unmanaged<nint, double>)Slot(cue, 6))(cue); // GetStartTime
        double duration = ((delegate* unmanaged<nint, double>)Slot(cue, 7))(cue); // GetDuration
        uint lines = ((delegate* unmanaged<nint, uint>)Slot(cue, 12))(cue); // GetLineCount
        var text = new System.Text.StringBuilder();
        for (uint l = 0; l < lines; l++)
        {
            nint line;
            if (((delegate* unmanaged<nint, uint, nint*, int>)Slot(cue, 13))(cue, l, &line) >= 0 && line != 0) // GetLine
            {
                if (text.Length > 0)
                {
                    text.Append('\n');
                }

                text.Append(TakeString(line, 3)); // IMFTimedTextFormattedText::GetText
                Release(line);
            }
        }

        TimeSpan from = TimeSpan.FromSeconds(Math.Max(0, start));
        TimeSpan? to = duration > 0 && !double.IsInfinity(duration) ? from + TimeSpan.FromSeconds(duration) : null;
        _client.OnTimedText(trackId.ToString(CultureInfo.InvariantCulture), from, to, System.Security.SecurityElement.Escape(text.ToString()) ?? string.Empty);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // IMFTimedTextNotify: TrackAdded, TrackRemoved, TrackSelected, TrackReadyStateChanged, Error, Cue, Reset
    // -----------------------------------------------------------------------------------------------------------------

    private nint CreateTextNotify()
    {
        if (s_textNotifyVtable == 0)
        {
            nint* vtable = (nint*)NativeMemory.Alloc(10, (nuint)sizeof(nint));
            vtable[0] = (nint)(delegate* unmanaged<nint, Guid*, nint*, int>)&TextNotifyQueryInterface;
            vtable[1] = (nint)(delegate* unmanaged<nint, uint>)&NotifyAddRef;
            vtable[2] = (nint)(delegate* unmanaged<nint, uint>)&NotifyRelease;
            vtable[3] = (nint)(delegate* unmanaged<nint, uint, void>)&TextTrackChanged;   // TrackAdded
            vtable[4] = (nint)(delegate* unmanaged<nint, uint, void>)&TextTrackChanged;   // TrackRemoved
            vtable[5] = (nint)(delegate* unmanaged<nint, uint, int, void>)&TextTrackSelected;
            vtable[6] = (nint)(delegate* unmanaged<nint, uint, void>)&TextTrackChanged;   // TrackReadyStateChanged
            vtable[7] = (nint)(delegate* unmanaged<nint, int, int, uint, void>)&TextError;
            vtable[8] = (nint)(delegate* unmanaged<nint, int, double, nint, void>)&TextCue;
            vtable[9] = (nint)(delegate* unmanaged<nint, void>)&TextReset;
            s_textNotifyVtable = (nint)vtable;
        }

        var obj = (NotifyObject*)NativeMemory.AllocZeroed((nuint)sizeof(NotifyObject));
        obj->Vtable = s_textNotifyVtable;
        obj->RefCount = 1;
        obj->Player = GCHandle.ToIntPtr(_self);
        return (nint)obj;
    }

    private static MediaFoundationMediaPlayer? PlayerOf(nint self)
    {
        try
        {
            return GCHandle.FromIntPtr(((NotifyObject*)self)->Player).Target is MediaFoundationMediaPlayer player && !player._disposed ? player : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    [UnmanagedCallersOnly]
    private static int TextNotifyQueryInterface(nint self, Guid* iid, nint* result)
    {
        if (*iid == s_iidUnknown || *iid == s_iidTimedTextNotify)
        {
            Interlocked.Increment(ref ((NotifyObject*)self)->RefCount);
            *result = self;
            return 0;
        }

        *result = 0;
        return unchecked((int)0x80004002);
    }

    [UnmanagedCallersOnly]
    private static void TextTrackChanged(nint self, uint trackId)
    {
        if (PlayerOf(self) is { } player)
        {
            player.Post(() =>
            {
                player.ReadTracks();
                player._client.OnTracksChanged();
            });
        }
    }

    [UnmanagedCallersOnly]
    private static void TextTrackSelected(nint self, uint trackId, int selected)
    {
        if (PlayerOf(self) is { } player)
        {
            player.Post(player.ReadTracks);
        }
    }

    [UnmanagedCallersOnly]
    private static void TextError(nint self, int errorCode, int extendedErrorCode, uint sourceTrackId) =>
        System.Diagnostics.Trace.WriteLine($"WinForms-NT Media Foundation timed text: error {errorCode} (0x{extendedErrorCode:X8}) in track {sourceTrackId}.");

    [UnmanagedCallersOnly]
    private static void TextCue(nint self, int cueEvent, double currentTime, nint cue)
    {
        try
        {
            PlayerOf(self)?.OnCue(cueEvent, currentTime, cue);
        }
        catch (Exception e)
        {
            System.Diagnostics.Trace.WriteLine("WinForms-NT Media Foundation timed text: " + e);
        }
    }

    [UnmanagedCallersOnly]
    private static void TextReset(nint self)
    {
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)]
        public ushort Type;

        [FieldOffset(8)]
        public nint Pointer;
    }

    [LibraryImport("ole32.dll")]
    private static partial int PropVariantClear(PropVariant* value);
}
