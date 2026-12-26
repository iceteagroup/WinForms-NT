// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace System.Windows.Forms.Platform.Apple;

/// <summary>
/// The balance of the AVFoundation backend (docs/MEDIA.md): AVPlayer has no pan, so the audio of the item goes through
/// an <c>MTAudioProcessingTap</c> (MediaToolbox) attached with an <c>AVMutableAudioMix</c>
/// (<c>AVMutableAudioMixInputParameters.audioTapProcessor</c>) that scales the left and right channels. The tap's
/// storage is native memory holding the balance and the processing format, read on the audio thread; the player writes
/// the balance there. Taps apply to file-based assets (and streams through the resource loader), not to HTTP Live Streaming.
/// </summary>
internal static unsafe class AVFoundationAudioTap
{
    private static bool s_loaded;
    private static delegate* unmanaged<nint, Callbacks*, uint, nint*, int> MTAudioProcessingTapCreate;
    private static delegate* unmanaged<nint, long, nint, uint*, nint, long*, int> MTAudioProcessingTapGetSourceAudio;
    private static delegate* unmanaged<nint, nint> MTAudioProcessingTapGetStorage;

    /// <summary>The storage of a tap: the balance (written by the player) and the format (from <c>prepare</c>).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Storage
    {
        public float Balance;
        public int IsFloat;
        public int NonInterleaved;
        public int BitsPerChannel;
        public int Channels;
    }

    /// <summary><c>MTAudioProcessingTapCallbacks</c>.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Callbacks
    {
        public int Version;
        public nint ClientInfo;
        public nint Init;
        public nint Finalize;
        public nint Prepare;
        public nint Unprepare;
        public nint Process;
    }

    private static bool Load()
    {
        if (s_loaded)
        {
            return MTAudioProcessingTapCreate != null;
        }

        s_loaded = true;
        if (!NativeLibrary.TryLoad("/System/Library/Frameworks/MediaToolbox.framework/MediaToolbox", out nint toolbox)
            || !NativeLibrary.TryGetExport(toolbox, "MTAudioProcessingTapCreate", out nint create)
            || !NativeLibrary.TryGetExport(toolbox, "MTAudioProcessingTapGetSourceAudio", out nint source)
            || !NativeLibrary.TryGetExport(toolbox, "MTAudioProcessingTapGetStorage", out nint storage))
        {
            return false;
        }

        MTAudioProcessingTapCreate = (delegate* unmanaged<nint, Callbacks*, uint, nint*, int>)create;
        MTAudioProcessingTapGetSourceAudio = (delegate* unmanaged<nint, long, nint, uint*, nint, long*, int>)source;
        MTAudioProcessingTapGetStorage = (delegate* unmanaged<nint, nint>)storage;
        return true;
    }

    /// <summary>
    ///  Attaches a balance tap to the audio tracks of <paramref name="item"/> (worker thread, the item ready); returns
    ///  the storage whose <see cref="Storage.Balance"/> the player sets, or null (no MediaToolbox, no audio track).
    /// </summary>
    internal static Storage* Attach(nint item, double balance)
    {
        if (!Load() || AVFObjC.Class("AVMutableAudioMix") == 0)
        {
            return null;
        }

        nint asset = AVFObjC.MsgSend(item, AVFObjC.Sel("asset"));
        nint tracks = AVFObjC.MsgSend(asset, AVFObjC.Sel("tracksWithMediaType:"), AVFObjC.MediaTypeAudio);
        long count = tracks == 0 ? 0 : AVFObjC.MsgSend(tracks, AVFObjC.Sel("count"));
        if (count == 0)
        {
            return null;
        }

        // One storage for the item (every audio track's tap reads it); freed by the last tap's finalize.
        var storage = (Storage*)NativeMemory.AllocZeroed((nuint)sizeof(Storage) + 8);
        storage->Balance = (float)balance;
        int* references = (int*)((byte*)storage + sizeof(Storage));
        nint parameters = AVFObjC.MsgSend(AVFObjC.Class("NSMutableArray"), AVFObjC.Sel("array"));
        for (long i = 0; i < count; i++)
        {
            nint track = AVFObjC.MsgSend(tracks, AVFObjC.Sel("objectAtIndex:"), (nint)i);
            Callbacks callbacks = new()
            {
                Version = 0, // kMTAudioProcessingTapCallbacksVersion_0
                ClientInfo = (nint)storage,
                Init = (nint)(delegate* unmanaged<nint, nint, nint*, void>)&TapInit,
                Finalize = (nint)(delegate* unmanaged<nint, void>)&TapFinalize,
                Prepare = (nint)(delegate* unmanaged<nint, long, nint, void>)&TapPrepare,
                Unprepare = (nint)(delegate* unmanaged<nint, void>)&TapUnprepare,
                Process = (nint)(delegate* unmanaged<nint, long, uint, nint, long*, uint*, void>)&TapProcess,
            };
            nint tap;
            if (MTAudioProcessingTapCreate(0, &callbacks, 2 /* kMTAudioProcessingTapCreationFlag_PostEffects */, &tap) != 0 || tap == 0)
            {
                continue;
            }

            Interlocked.Increment(ref *references);
            nint input = AVFObjC.MsgSend(AVFObjC.Class("AVMutableAudioMixInputParameters"), AVFObjC.Sel("audioMixInputParametersWithTrack:"), track);
            AVFObjC.MsgSend(input, AVFObjC.Sel("setAudioTapProcessor:"), tap);
            AVFObjC.CFRelease(tap); // retained by the input parameters
            AVFObjC.MsgSend(parameters, AVFObjC.Sel("addObject:"), input);
        }

        if (*references == 0)
        {
            NativeMemory.Free(storage);
            return null;
        }

        nint mix = AVFObjC.MsgSend(AVFObjC.Class("AVMutableAudioMix"), AVFObjC.Sel("audioMix"));
        AVFObjC.MsgSend(mix, AVFObjC.Sel("setInputParameters:"), parameters);
        AVFObjC.MsgSend(item, AVFObjC.Sel("setAudioMix:"), mix);
        return storage;
    }

    [UnmanagedCallersOnly]
    private static void TapInit(nint tap, nint clientInfo, nint* storageOut) => *storageOut = clientInfo;

    [UnmanagedCallersOnly]
    private static void TapFinalize(nint tap)
    {
        var storage = (Storage*)MTAudioProcessingTapGetStorage(tap);
        int* references = (int*)((byte*)storage + sizeof(Storage));
        if (Interlocked.Decrement(ref *references) == 0)
        {
            NativeMemory.Free(storage);
        }
    }

    [UnmanagedCallersOnly]
    private static void TapPrepare(nint tap, long maxFrames, nint format)
    {
        // AudioStreamBasicDescription: mSampleRate (8), mFormatID, mFormatFlags, mBytesPerPacket, mFramesPerPacket,
        // mBytesPerFrame, mChannelsPerFrame, mBitsPerChannel, mReserved.
        var storage = (Storage*)MTAudioProcessingTapGetStorage(tap);
        uint flags = *(uint*)(format + 12);
        storage->IsFloat = (flags & 1) != 0 ? 1 : 0;                   // kAudioFormatFlagIsFloat
        storage->NonInterleaved = (flags & (1 << 5)) != 0 ? 1 : 0;     // kAudioFormatFlagIsNonInterleaved
        storage->Channels = (int)*(uint*)(format + 28);
        storage->BitsPerChannel = (int)*(uint*)(format + 32);
    }

    [UnmanagedCallersOnly]
    private static void TapUnprepare(nint tap)
    {
    }

    [UnmanagedCallersOnly]
    private static void TapProcess(nint tap, long frames, uint flags, nint bufferList, long* framesOut, uint* flagsOut)
    {
        if (MTAudioProcessingTapGetSourceAudio(tap, frames, bufferList, flagsOut, 0, framesOut) != 0)
        {
            return;
        }

        var storage = (Storage*)MTAudioProcessingTapGetStorage(tap);
        float balance = Volatile.Read(ref storage->Balance);
        if (balance == 0 || storage->Channels < 2)
        {
            return;
        }

        float left = balance > 0 ? 1 - balance : 1, right = balance < 0 ? 1 + balance : 1;
        long count = *framesOut;

        // AudioBufferList: mNumberBuffers (4, padded to 8), then AudioBuffers of mNumberChannels, mDataByteSize, mData.
        uint buffers = *(uint*)bufferList;
        byte* first = (byte*)bufferList + 8;
        if (storage->NonInterleaved != 0)
        {
            for (uint b = 0; b < buffers && b < 2; b++)
            {
                byte* buffer = first + (b * 16);
                Scale(*(void**)(buffer + 8), count, 1, 0, b == 0 ? left : right, storage->IsFloat != 0, storage->BitsPerChannel);
            }
        }
        else if (buffers > 0)
        {
            int channels = (int)*(uint*)first;
            void* data = *(void**)(first + 8);
            Scale(data, count, channels, 0, left, storage->IsFloat != 0, storage->BitsPerChannel);
            Scale(data, count, channels, 1, right, storage->IsFloat != 0, storage->BitsPerChannel);
        }
    }

    /// <summary>Scales one channel of <paramref name="frames"/> frames (float 32 or integer 16 samples).</summary>
    private static void Scale(void* data, long frames, int stride, int channel, float gain, bool isFloat, int bits)
    {
        if (data == null || gain == 1)
        {
            return;
        }

        if (isFloat && bits == 32)
        {
            float* samples = (float*)data;
            for (long f = 0; f < frames; f++)
            {
                samples[(f * stride) + channel] *= gain;
            }
        }
        else if (!isFloat && bits == 16)
        {
            short* samples = (short*)data;
            for (long f = 0; f < frames; f++)
            {
                samples[(f * stride) + channel] = (short)(samples[(f * stride) + channel] * gain);
            }
        }
    }
}
